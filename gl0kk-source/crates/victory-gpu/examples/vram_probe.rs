//! Where the driver puts what the layer makes: the card's own memory or the
//! PC's memory shared with it, as the system counts it for this process
//! (`QueryVideoMemoryInfo`, local and non-local use). Upload buffers of three
//! sizes, write-back custom buffers, card buffers, and command lists that
//! record many copies, each made, written, then released.
//!
//!     cargo run --release -p victory-gpu --example vram_probe -- [vendor id in hex, default 1002]
use windows::Win32::Graphics::Direct3D::D3D_FEATURE_LEVEL_12_0;
use windows::Win32::Graphics::Direct3D12::*;
use windows::Win32::Graphics::Dxgi::Common::*;
use windows::Win32::Graphics::Dxgi::*;
use windows::Win32::System::Threading::{CreateEventW, INFINITE, WaitForSingleObject};
use windows::core::Interface;

fn usage(adapter: &IDXGIAdapter3) -> (u64, u64, u64) {
    let mut own = DXGI_QUERY_VIDEO_MEMORY_INFO::default();
    let mut shared = DXGI_QUERY_VIDEO_MEMORY_INFO::default();
    // SAFETY: plain queries that fill our structures.
    unsafe {
        let _ = adapter.QueryVideoMemoryInfo(0, DXGI_MEMORY_SEGMENT_GROUP_LOCAL, &mut own);
        let _ = adapter.QueryVideoMemoryInfo(0, DXGI_MEMORY_SEGMENT_GROUP_NON_LOCAL, &mut shared);
    }
    (own.CurrentUsage >> 20, shared.CurrentUsage >> 20, own.Budget >> 20)
}

fn main() -> windows::core::Result<()> {
    let vendor = std::env::args().nth(1).and_then(|v| u32::from_str_radix(&v, 16).ok()).unwrap_or(0x1002);
    // SAFETY: plain D3D12 calls with valid out pointers; every list is waited for.
    unsafe {
        let factory: IDXGIFactory4 = CreateDXGIFactory2(DXGI_CREATE_FACTORY_FLAGS(0))?;
        let mut adapter = None;
        for i in 0.. {
            let Ok(a) = factory.EnumAdapters1(i) else { break };
            let d = a.GetDesc1()?;
            if d.VendorId == vendor && adapter.is_none() {
                println!("adapter {i}: {}", String::from_utf16_lossy(&d.Description).trim_end_matches('\0'));
                adapter = Some(a);
            }
        }
        let adapter = adapter.ok_or_else(windows::core::Error::empty)?;
        let a3: IDXGIAdapter3 = adapter.cast()?;
        let mut device: Option<ID3D12Device> = None;
        D3D12CreateDevice(&adapter, D3D_FEATURE_LEVEL_12_0, &mut device)?;
        let device = device.ok_or_else(windows::core::Error::empty)?;
        let mut last = usage(&a3);
        println!("device made: card {} MB, shared {} MB (budget {} MB)", last.0, last.1, last.2);
        let mut say = |step: &str| {
            let now = usage(&a3);
            println!(
                "{step:60} card {:6} MB ({:+6}), shared {:6} MB ({:+6})",
                now.0,
                now.0 as i64 - last.0 as i64,
                now.1,
                now.1 as i64 - last.1 as i64
            );
            last = now;
        };
        let buffer = |kind: D3D12_HEAP_PROPERTIES, size: u64, uav: bool, state: D3D12_RESOURCE_STATES| -> windows::core::Result<ID3D12Resource> {
            let mut r: Option<ID3D12Resource> = None;
            device.CreateCommittedResource(
                &kind,
                D3D12_HEAP_FLAG_NONE,
                &D3D12_RESOURCE_DESC {
                    Dimension: D3D12_RESOURCE_DIMENSION_BUFFER,
                    Width: size,
                    Height: 1,
                    DepthOrArraySize: 1,
                    MipLevels: 1,
                    SampleDesc: DXGI_SAMPLE_DESC { Count: 1, Quality: 0 },
                    Layout: D3D12_TEXTURE_LAYOUT_ROW_MAJOR,
                    Flags: if uav { D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS } else { D3D12_RESOURCE_FLAG_NONE },
                    ..Default::default()
                },
                state,
                None,
                &mut r,
            )?;
            Ok(r.unwrap())
        };
        let upload = D3D12_HEAP_PROPERTIES { Type: D3D12_HEAP_TYPE_UPLOAD, ..Default::default() };
        let wb = D3D12_HEAP_PROPERTIES {
            Type: D3D12_HEAP_TYPE_CUSTOM,
            CPUPageProperty: D3D12_CPU_PAGE_PROPERTY_WRITE_BACK,
            MemoryPoolPreference: D3D12_MEMORY_POOL_L0,
            ..Default::default()
        };
        let card = D3D12_HEAP_PROPERTIES { Type: D3D12_HEAP_TYPE_DEFAULT, ..Default::default() };
        for (name, kind, count, size, uav, state, write) in [
            ("upload 64 KB", upload, 4096usize, 64u64 << 10, false, D3D12_RESOURCE_STATE_GENERIC_READ, true),
            ("upload 1 MB", upload, 256, 1 << 20, false, D3D12_RESOURCE_STATE_GENERIC_READ, true),
            ("upload 4 MB", upload, 64, 4 << 20, false, D3D12_RESOURCE_STATE_GENERIC_READ, true),
            ("upload 64 MB", upload, 4, 64 << 20, false, D3D12_RESOURCE_STATE_GENERIC_READ, true),
            ("write-back L0 4 MB", wb, 64, 4 << 20, true, D3D12_RESOURCE_STATE_COMMON, true),
            ("card 4 MB", card, 64, 4 << 20, true, D3D12_RESOURCE_STATE_COMMON, false),
        ] {
            let mut alive = Vec::with_capacity(count);
            for _ in 0..count {
                let r = buffer(kind, size, uav, state)?;
                if write {
                    let mut data = std::ptr::null_mut();
                    r.Map(0, None, Some(&mut data))?;
                    std::ptr::write_bytes(data.cast::<u8>(), 1, size as usize);
                }
                alive.push(r);
            }
            say(&format!("{count} x {name} ({} MB) alive", (count as u64 * size) >> 20));
            drop(alive);
            say("  ... released");
        }
        // Command lists: 400 allocators with a list each, 20,000 small copies each.
        let queue: ID3D12CommandQueue =
            device.CreateCommandQueue(&D3D12_COMMAND_QUEUE_DESC { Type: D3D12_COMMAND_LIST_TYPE_DIRECT, ..Default::default() })?;
        let fence: ID3D12Fence = device.CreateFence(0, D3D12_FENCE_FLAG_NONE)?;
        let event = CreateEventW(None, false, false, None)?;
        let (a, b) = (buffer(card, 1 << 20, false, D3D12_RESOURCE_STATE_COMMON)?, buffer(card, 1 << 20, false, D3D12_RESOURCE_STATE_COMMON)?);
        say("two card buffers of 1 MB");
        let n = 400usize;
        let mut lists = Vec::with_capacity(n);
        for _ in 0..n {
            let allocator: ID3D12CommandAllocator = device.CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT)?;
            let list: ID3D12GraphicsCommandList = device.CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, &allocator, None)?;
            list.Close()?;
            lists.push((allocator, list));
        }
        say(&format!("{n} allocators and lists, empty"));
        let mut value = 0;
        for (allocator, list) in &lists {
            allocator.Reset()?;
            list.Reset(allocator, None)?;
            for i in 0..20_000u64 {
                list.CopyBufferRegion(&b, (i * 4) % (1 << 20), &a, (i * 16) % (1 << 20), 4);
            }
            list.Close()?;
            queue.ExecuteCommandLists(&[Some(list.cast()?)]);
            value += 1;
            queue.Signal(&fence, value)?;
            fence.SetEventOnCompletion(value, event)?;
            WaitForSingleObject(event, INFINITE);
        }
        say(&format!("each of the {n} recorded 20,000 copies and ran"));
        for (allocator, list) in &lists {
            allocator.Reset()?;
            list.Reset(allocator, None)?;
            list.Close()?;
        }
        say("each reset");
        drop(lists);
        say("all lists gone");
        // Dispatches with root constants: what the driver keeps for them.
        use windows::Win32::Graphics::Direct3D::Fxc::D3DCompile;
        use windows::Win32::Graphics::Direct3D::ID3DBlob;
        const SOURCE: &str = "#define RS \"RootConstants(num32BitConstants=4, b0), UAV(u0)\"\n\
            cbuffer C : register(b0) { uint4 v; };\n\
            RWByteAddressBuffer o : register(u0);\n\
            [RootSignature(RS)] [numthreads(1,1,1)] void main() { o.Store(0, v.x + v.y); }\n";
        let mut code: Option<ID3DBlob> = None;
        D3DCompile(SOURCE.as_ptr().cast(), SOURCE.len(), windows::core::s!("probe"), None, None, windows::core::s!("main"), windows::core::s!("cs_5_1"), 0, 0, &mut code, None)?;
        let code = code.ok_or_else(windows::core::Error::empty)?;
        let bytes = std::slice::from_raw_parts(code.GetBufferPointer().cast::<u8>(), code.GetBufferSize());
        let root: ID3D12RootSignature = device.CreateRootSignature(0, bytes)?;
        let pso: ID3D12PipelineState = device.CreateComputePipelineState(&D3D12_COMPUTE_PIPELINE_STATE_DESC {
            pRootSignature: std::mem::transmute_copy(&root),
            CS: D3D12_SHADER_BYTECODE { pShaderBytecode: bytes.as_ptr().cast(), BytecodeLength: bytes.len() },
            ..Default::default()
        })?;
        let out = buffer(card, 1 << 16, true, D3D12_RESOURCE_STATE_COMMON)?;
        say("a compute pipeline and a 64 KB card buffer");
        for (n, per) in [(100usize, 20_000u32), (100, 100_000)] {
            let mut lists = Vec::with_capacity(n);
            for _ in 0..n {
                let allocator: ID3D12CommandAllocator = device.CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT)?;
                let list: ID3D12GraphicsCommandList = device.CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, &allocator, None)?;
                list.Close()?;
                lists.push((allocator, list));
            }
            say(&format!("{n} more allocators and lists, empty"));
            for (allocator, list) in &lists {
                allocator.Reset()?;
                list.Reset(allocator, &pso)?;
                list.SetComputeRootSignature(&root);
                list.SetComputeRootUnorderedAccessView(1, out.GetGPUVirtualAddress());
                for i in 0..per {
                    let v = [i, i ^ 7, 3, 4];
                    list.SetComputeRoot32BitConstants(0, 4, v.as_ptr().cast(), 0);
                    list.Dispatch(1, 1, 1);
                }
                list.Close()?;
                queue.ExecuteCommandLists(&[Some(list.cast()?)]);
                value += 1;
                queue.Signal(&fence, value)?;
                fence.SetEventOnCompletion(value, event)?;
                WaitForSingleObject(event, INFINITE);
            }
            say(&format!("each of the {n} recorded {per} dispatches with root constants and ran"));
            for (allocator, list) in &lists {
                allocator.Reset()?;
                list.Reset(allocator, None)?;
                list.Close()?;
            }
            say("each reset");
            drop(lists);
            say("all gone");
        }
        // The card's budget while the PC's memory fills (`ram` as the first
        // argument after the vendor: GB to take, 1 GB at a time, written).
        if let Some(gb) = std::env::args().nth(2).and_then(|v| v.strip_prefix("ram").and_then(|n| n.parse::<usize>().ok())) {
            use windows_sys::Win32::System::SystemInformation::{GlobalMemoryStatusEx, MEMORYSTATUSEX};
            let free = || {
                let mut m: MEMORYSTATUSEX = std::mem::zeroed();
                m.dwLength = size_of::<MEMORYSTATUSEX>() as u32;
                GlobalMemoryStatusEx(&mut m);
                (m.ullAvailPhys >> 20, m.ullAvailPageFile >> 20)
            };
            let mut taken: Vec<Vec<u8>> = Vec::new();
            for i in 0..=gb {
                let (phys, commit) = free();
                let now = usage(&a3);
                println!("RAM taken {i:3} GB: PC free {phys} MB, commit left {commit} MB; card budget {} MB", now.2);
                if i < gb {
                    if phys < 1500 {
                        println!("  stopped: under 1.5 GB of the PC's memory free");
                        break;
                    }
                    taken.push(vec![1u8; 1 << 30]);
                    std::thread::sleep(std::time::Duration::from_millis(300));
                }
            }
            drop(taken);
            std::thread::sleep(std::time::Duration::from_secs(2));
            let now = usage(&a3);
            println!("RAM given back: card budget {} MB", now.2);
            return Ok(());
        }
        // Shaders with big arrays of their own (scratch memory): what the
        // driver gives them when they are made and when they run.
        for n in [256u32, 1024, 4096] {
            let source = format!(
                "#define RS \"RootConstants(num32BitConstants=4, b0), UAV(u0)\"\n\
                 cbuffer C : register(b0) {{ uint4 v; }};\n\
                 RWByteAddressBuffer o : register(u0);\n\
                 [RootSignature(RS)] [numthreads(64,1,1)] void main(uint3 id : SV_DispatchThreadID) {{\n\
                 uint a[{n}];\n\
                 [loop] for (uint i = 0; i < {n}; i++) a[i] = i * v.x + id.x;\n\
                 uint s = 0;\n\
                 [loop] for (uint j = 0; j < 64; j++) s += a[(j * v.y + id.x) % {n}];\n\
                 o.Store((id.x * 4) % 65536, s); }}\n"
            );
            let mut code: Option<ID3DBlob> = None;
            if let Err(e) = D3DCompile(source.as_ptr().cast(), source.len(), windows::core::s!("probe"), None, None, windows::core::s!("main"), windows::core::s!("cs_5_1"), 0, 0, &mut code, None) {
                println!("array of {n}: no compile ({e})");
                continue;
            }
            let code = code.ok_or_else(windows::core::Error::empty)?;
            let bytes = std::slice::from_raw_parts(code.GetBufferPointer().cast::<u8>(), code.GetBufferSize());
            let root: ID3D12RootSignature = device.CreateRootSignature(0, bytes)?;
            let pso: ID3D12PipelineState = device.CreateComputePipelineState(&D3D12_COMPUTE_PIPELINE_STATE_DESC {
                pRootSignature: std::mem::transmute_copy(&root),
                CS: D3D12_SHADER_BYTECODE { pShaderBytecode: bytes.as_ptr().cast(), BytecodeLength: bytes.len() },
                ..Default::default()
            })?;
            say(&format!("a pipeline with an array of {n} words a thread, made"));
            let allocator: ID3D12CommandAllocator = device.CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT)?;
            let list: ID3D12GraphicsCommandList = device.CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, &allocator, &pso)?;
            list.SetComputeRootSignature(&root);
            list.SetComputeRootUnorderedAccessView(1, out.GetGPUVirtualAddress());
            let v = [3u32, 5, 0, 0];
            list.SetComputeRoot32BitConstants(0, 4, v.as_ptr().cast(), 0);
            list.Dispatch(4096, 1, 1);
            list.Close()?;
            queue.ExecuteCommandLists(&[Some(list.cast()?)]);
            value += 1;
            queue.Signal(&fence, value)?;
            fence.SetEventOnCompletion(value, event)?;
            WaitForSingleObject(event, INFINITE);
            say(&format!("  ... it ran 4096 groups of 64"));
            drop((list, allocator, pso, root));
            say("  ... released");
        }
    }
    Ok(())
}
