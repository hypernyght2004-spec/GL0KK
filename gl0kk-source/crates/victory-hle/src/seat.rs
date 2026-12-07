//! The player's seat in a vehicle, read from title memory, so that the
//! keyboard's stand-in pad drives with W and S as the triggers while the
//! player is a vehicle's driver, and with the PC layout's layers flies an
//! aircraft as a PC game does (`modules::gameinput`, `VICTORY_DRIVE_KEYS`).
//!
//! For the retail build only (Xbox Series 1.0.2.1): the addresses, and the
//! way through the title's entity pools, ECS components and seat manager,
//! are VIctory-MA's (`mousehook.rs`: `vehicle_seat` and `is_menu_or_paused`,
//! its pure-memory detection). For another build [`set_base`] is never
//! called and nothing is read. Unlike MA, every read goes through
//! `ReadProcessMemory` on our own process: a pointer gone stale (an entity
//! freed, a load) reads as nothing instead of faulting the poll thread.

use std::ffi::c_void;
use std::sync::Mutex;
use std::sync::atomic::{AtomicU8, AtomicUsize, Ordering};
use std::time::{Duration, Instant};

use windows_sys::Win32::System::Diagnostics::Debug::ReadProcessMemory;
use windows_sys::Win32::System::Threading::GetCurrentProcess;

// Offsets from the image's base (RVAs from the preferred base 0x140000000).
/// The local player (`CPed*`); 0 before a player exists.
const LOCAL_PLAYER: u64 = 0x0ab5_6e38;
/// Frontend, pause and modal flags.
const UI_FRONTEND_ACTIVE: u64 = 0x0984_8c01;
const USER_PAUSE: u64 = 0x0abb_e2e0;
const MENU_PAUSE: u64 = 0x0abb_e2e1;
const SYS_PAUSE: u64 = 0x0744_6278;
const EXTRA_PAUSE: u64 = 0x0745_3ed0;
const UI_MODAL_MGR: u64 = 0x09e2_4df8;
/// The HUD manager, its components by name hash, and the standard state
/// function a component's table holds at `+0x28`.
const UI_HUD_MGR: u64 = 0x0999_abd8;
const HUD_STD_STATE_VFN: u64 = 0x04df_8430;
/// `joaat("pause_menu")`, `joaat("shop_menu")`, `joaat("hud_quick_select")`
/// (the weapon, equipment and radio wheel: play goes on behind it).
const HUD_PAUSE_MENU: u32 = 0x01c4_6ad2;
const HUD_SHOP_MENU: u32 = 0x4ce0_2008;
const HUD_QUICK_SELECT: u32 = 0x2c79_0e9c;

/// Entity types at `entity + 0x30`, and a handle's index part.
const ENTITY_TYPE_VEHICLE: u8 = 2;
const ENTITY_TYPE_PED: u8 = 3;
const INVALID_HANDLE_IDX: u32 = 0x0001_ffff;

/// `CVehicleModelInfo` (`vehicle + 0x20`): `+0x99 & 7 == 5` is a vehicle's,
/// and `+0x1dc` its kind (1 plane, 5 helicopter, 6 blimp: aircraft).
const MODEL_TYPE_MASK: u8 = 0x07;
const MODEL_TYPE_VEHICLE: u8 = 5;
const VEH_MODEL_TYPE_OFF: u64 = 0x1dc;
const VEH_TYPE_AIRCRAFT_MASK: u32 = 0x62;

/// The peds' ECS component table: stride, map, pools; the components that
/// say which vehicle a ped sits in (`0x47`: `+0x10 & 0x20`, `+0x898`;
/// `0x46`, the fallback: `+0xdb2 & 1`, `+0xda0`).
const PED_COMP_STRIDE: u64 = 0x0abb_eecc;
const PED_COMP_MAP: u64 = 0x0abb_eed8;
const PED_COMP_POOLS: u64 = 0x0abb_eee8;
const PED_COMP_VEH_ALT: usize = 0x46;
const PED_COMP_VEHICLE: usize = 0x47;
const PED_IN_VEHICLE_BIT: u32 = 0x20;

/// The ped pool (`CPed::ms_pPool`), and the entity pools' ped entry.
const PED_POOL: u64 = 0x0abb_6918;
const ENTITY_POOL_PED: u64 = 0x0abb_e7d8;

/// The component registry by entity type, and the vehicles' seat
/// component's slot in it.
const GLOBAL_COMP_REGISTRY: u64 = 0x0abb_f3b0;
const GLOBAL_COMP_REG_STRIDE: u64 = 0x238;
const VEH_SEAT_COMP_SLOT_OFF: u64 = 0x77;

/// The mapped title image's base; 0 until [`set_base`].
static BASE: AtomicUsize = AtomicUsize::new(0);

/// Where the retail build's image is mapped; called before the title runs,
/// and only for that build.
pub fn set_base(base: usize) {
    BASE.store(base, Ordering::Release);
}

/// The player's seat: none (on foot), a vehicle's driver's seat (cars,
/// bikes, boats), an aircraft's pilot seat (planes, helicopters, blimps),
/// or another seat.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Seat {
    None,
    Driver,
    AircraftPilot,
    Passenger,
}

/// The player's seat now: [`Seat::None`] on foot, and in a menu, a pause or
/// a loading screen too. Looked at again every 25 ms at most.
pub fn seat() -> Seat {
    static LOOKED: Mutex<(Option<Instant>, Seat)> = Mutex::new((None, Seat::None));
    static LAST: AtomicU8 = AtomicU8::new(Seat::None as u8);
    let mut looked = LOOKED.lock().unwrap_or_else(|e| e.into_inner());
    if let (Some(at), seat) = *looked
        && at.elapsed() < Duration::from_millis(25)
    {
        return seat;
    }
    let base = BASE.load(Ordering::Acquire) as u64;
    let seat = if base == 0 || menu_or_paused(base) {
        Seat::None
    } else {
        read::<u64>(base + LOCAL_PLAYER).map_or(Seat::None, |player| seat_of(base, player))
    };
    if LAST.swap(seat as u8, Ordering::Relaxed) != seat as u8 {
        tracing::info!(?seat, "vehicle seat changed");
    }
    *looked = (Some(Instant::now()), seat);
    seat
}

/// A `T` at `at` in our own process; `None` where nothing can be read.
fn read<T: Copy + Default>(at: u64) -> Option<T> {
    if !(0x1_0000..1 << 47).contains(&at) {
        return None;
    }
    let mut value = T::default();
    let mut got = 0usize;
    // SAFETY: copies at most `size_of::<T>()` bytes into `value`, a plain
    // number; the call fails instead of faulting where memory cannot be read.
    let ok = unsafe {
        ReadProcessMemory(
            GetCurrentProcess(),
            at as *const c_void,
            (&raw mut value).cast(),
            size_of::<T>(),
            &mut got,
        )
    };
    (ok != 0 && got == size_of::<T>()).then_some(value)
}

fn ptr_ok(at: u64) -> bool {
    at >= 0x1_0000 && (at >> 47) == 0 && (at & 3) == 0
}

fn ptr_ok_u16(at: u64) -> bool {
    at >= 0x1_0000 && (at >> 47) == 0 && (at & 1) == 0
}

/// MA's `is_menu_or_paused`, without MA's own overlays (its F1 menu and map
/// hook): frontend, pause or modal UI up, the pause or shop menu shown, or
/// no player yet. The radial wheel is play, not a menu.
fn menu_or_paused(base: u64) -> bool {
    let set = |rva: u64| read::<u8>(base + rva).is_none_or(|v| v != 0);
    if set(UI_FRONTEND_ACTIVE)
        || set(USER_PAUSE)
        || set(MENU_PAUSE)
        || set(SYS_PAUSE)
        || read::<u64>(base + LOCAL_PLAYER).is_none_or(|p| p == 0)
    {
        return true;
    }
    if let Some(mgr) = read::<u64>(base + UI_HUD_MGR).filter(|&m| ptr_ok(m))
        && let Some(entries) = read::<u64>(mgr + 0x20)
        && let Some(count) = read::<u16>(mgr + 0x28).map(usize::from)
        && (1..=4096).contains(&count)
        && ptr_ok(entries)
    {
        if hud_visible(base, entries, count, HUD_PAUSE_MENU) || hud_visible(base, entries, count, HUD_SHOP_MENU) {
            return true;
        }
        if hud_visible(base, entries, count, HUD_QUICK_SELECT) {
            return false;
        }
    }
    if read::<u32>(base + EXTRA_PAUSE).is_none_or(|v| v != 0) {
        return true;
    }
    read::<u64>(base + UI_MODAL_MGR)
        .filter(|&m| ptr_ok(m))
        .and_then(|m| read::<u32>(m + 0x14))
        .is_some_and(|v| v != 0)
}

/// Whether the HUD component named `hash` is shown: found in the sorted
/// table of `count` 16-byte entries (hash, component), a standard
/// component, in state 2, not suppressed, and visible.
fn hud_visible(base: u64, entries: u64, count: usize, hash: u32) -> bool {
    let (mut low, mut high) = (0usize, count);
    while low < high {
        let mid = low + (high - low) / 2;
        let entry = entries + (mid as u64) * 16;
        let Some(entry_hash) = read::<u32>(entry) else {
            return false;
        };
        match entry_hash.cmp(&hash) {
            std::cmp::Ordering::Less => low = mid + 1,
            std::cmp::Ordering::Greater => high = mid,
            std::cmp::Ordering::Equal => {
                let shown = || -> Option<bool> {
                    let comp = read::<u64>(entry + 8).filter(|&c| ptr_ok(c))?;
                    let table = read::<u64>(comp).filter(|&t| ptr_ok(t))?;
                    if read::<u64>(table + 0x28)? != base + HUD_STD_STATE_VFN
                        || read::<u8>(comp + 0x3a)? != 2
                        || read::<u16>(comp + 0x38)? != 0
                    {
                        return Some(false);
                    }
                    let visible = read::<u32>(comp + 0x34)?;
                    Some((visible & 2) != 0 || (visible & 1) == 0)
                };
                return shown().unwrap_or(false);
            }
        }
    }
    false
}

/// An entity's ECS component from a `(stride, map, pools)` table.
fn ecs_slot(entity: usize, stride: usize, map: u64, pools: u64, comp: usize) -> Option<u64> {
    if entity == INVALID_HANDLE_IDX as usize
        || !(1..=512).contains(&stride)
        || comp >= stride
        || !ptr_ok_u16(map)
        || !ptr_ok(pools)
    {
        return None;
    }
    let slot = read::<u16>(map + ((entity * stride + comp) as u64) * 2)?;
    if slot == 0xffff {
        return None;
    }
    let pool = read::<u64>(pools + (comp as u64) * 16)?;
    let size = read::<u64>(pools + (comp as u64) * 16 + 8)?;
    if !ptr_ok(pool) || !(1..=0x4_0000).contains(&size) {
        return None;
    }
    let at = pool.checked_add(u64::from(slot).checked_mul(size)?)?;
    ptr_ok(at).then_some(at)
}

/// A ped's ECS component `comp`.
fn ped_comp(base: u64, ped_handle: u32, comp: usize) -> Option<u64> {
    if ped_handle & 0x003e_0000 != 0x0006_0000 {
        return None;
    }
    let entity = (ped_handle & INVALID_HANDLE_IDX) as usize;
    let stride = read::<u32>(base + PED_COMP_STRIDE)? as usize;
    let map = read::<u64>(base + PED_COMP_MAP)?;
    let pools = read::<u64>(base + PED_COMP_POOLS)?;
    ecs_slot(entity, stride, map, pools, comp)
}

/// The ped a seat's pool reference names, if it is a live ped.
fn ped_from_ref(base: u64, ped_ref: u32) -> Option<u64> {
    let index = ped_ref & INVALID_HANDLE_IDX;
    if index == INVALID_HANDLE_IDX {
        return None;
    }
    let pool = read::<u64>(base + PED_POOL)
        .filter(|&p| ptr_ok(p))
        .or_else(|| read::<u64>(base + ENTITY_POOL_PED).filter(|&p| ptr_ok(p)))?;
    let storage = read::<u64>(pool)?;
    let size = u64::from(read::<u32>(pool + 0x08)?);
    let flags = read::<u64>(pool + 0x28)?;
    let occupied = read::<u32>(pool + 0x30)?;
    if !ptr_ok(storage) || !ptr_ok(flags) || occupied == 0 || !(1..=0x4_0000).contains(&size) {
        return None;
    }
    let flag = read::<u32>(flags + u64::from(index) * 4)?;
    if flag & occupied != occupied || flag & 0x07fe_0000 != ped_ref & 0xfffe_0000 {
        return None;
    }
    let ped = storage.checked_add(u64::from(index).checked_mul(size)?)?;
    (ptr_ok(ped) && read::<u8>(ped + 0x30)? == ENTITY_TYPE_PED).then_some(ped)
}

/// The vehicle the player sits in, by the ped's components (`0x47`, then
/// `0x46`).
fn vehicle_of(base: u64, player: u64, ped_handle: u32) -> Option<u64> {
    if !ptr_ok(player) || read::<u8>(player + 0x30)? != ENTITY_TYPE_PED {
        return None;
    }
    let vehicle = |veh: u64| ptr_ok(veh) && read::<u8>(veh + 0x30) == Some(ENTITY_TYPE_VEHICLE);
    if let Some(comp) = ped_comp(base, ped_handle, PED_COMP_VEHICLE)
        && read::<u32>(comp + 0x10).is_some_and(|flags| flags & PED_IN_VEHICLE_BIT != 0)
        && let Some(veh) = read::<u64>(comp + 0x898)
        && vehicle(veh)
    {
        return Some(veh);
    }
    if let Some(comp) = ped_comp(base, ped_handle, PED_COMP_VEH_ALT)
        && read::<u8>(comp + 0xdb2).is_some_and(|b| b & 1 != 0)
        && let Some(veh) = read::<u64>(comp + 0xda0)
        && vehicle(veh)
    {
        return Some(veh);
    }
    None
}

/// A vehicle's seat component.
fn seat_comp(base: u64, veh_handle: u32) -> Option<u64> {
    if veh_handle & 0x003e_0000 != 0x0004_0000 {
        return None;
    }
    let entity = (veh_handle & INVALID_HANDLE_IDX) as usize;
    if entity == INVALID_HANDLE_IDX as usize {
        return None;
    }
    let kind = u64::from((veh_handle >> 17) & 0x1f);
    let registry = base + GLOBAL_COMP_REGISTRY + kind * GLOBAL_COMP_REG_STRIDE;
    let stride = read::<u32>(registry + 0x14)? as usize;
    let slot = usize::from(read::<u8>(registry + VEH_SEAT_COMP_SLOT_OFF)?);
    if slot == 0xff {
        return None;
    }
    let map = read::<u64>(registry + 0x20)?;
    let pools = read::<u64>(registry + 0x30)?;
    ecs_slot(entity, stride, map, pools, slot)
}

/// Whether `player` sits in `vehicle`'s driver's seat (its seat manager at
/// the seat component's `+0x40`).
fn drives(base: u64, vehicle: u64, player: u64) -> bool {
    let driver = || -> Option<bool> {
        let veh_handle = read::<u32>(vehicle + 0x9c)?;
        let seats = seat_comp(base, veh_handle)? + 0x40;
        let driver_seat = u64::from(read::<u8>(seats)?);
        if driver_seat > 0x0f {
            return Some(false);
        }
        let ped_ref = read::<u32>(seats + 0x44 + driver_seat * 4)?;
        Some(ped_from_ref(base, ped_ref) == Some(player))
    };
    driver().unwrap_or(false)
}

/// Whether `vehicle` is a plane, helicopter or blimp.
fn aircraft(vehicle: u64) -> bool {
    let vehicle = vehicle & !0x0f;
    let kind = || -> Option<bool> {
        if !ptr_ok(vehicle) {
            return Some(false);
        }
        let model = read::<u64>(vehicle + 0x20).filter(|&m| ptr_ok(m))?;
        if read::<u8>(model + 0x99)? & MODEL_TYPE_MASK != MODEL_TYPE_VEHICLE {
            return Some(false);
        }
        let kind = read::<u32>(model + VEH_MODEL_TYPE_OFF)?;
        Some(kind <= 6 && (VEH_TYPE_AIRCRAFT_MASK >> kind) & 1 != 0)
    };
    kind().unwrap_or(false)
}

/// The seat `player` sits in.
fn seat_of(base: u64, player: u64) -> Seat {
    if !ptr_ok(player) {
        return Seat::None;
    }
    let Some(ped_handle) = read::<u32>(player + 0x9c) else {
        return Seat::None;
    };
    let Some(vehicle) = vehicle_of(base, player, ped_handle) else {
        return Seat::None;
    };
    if !drives(base, vehicle, player) {
        Seat::Passenger
    } else if aircraft(vehicle) {
        Seat::AircraftPilot
    } else {
        Seat::Driver
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A fake title: globals at their offsets in `arena`, pools and
    /// components in buffers of their own, as MA's test wires them.
    #[test]
    fn the_seat_is_none_driver_pilot_or_passenger() {
        fn put32(at: &mut [u8], off: usize, v: u32) {
            at[off..off + 4].copy_from_slice(&v.to_le_bytes());
        }
        fn put64(at: &mut [u8], off: usize, v: u64) {
            at[off..off + 8].copy_from_slice(&v.to_le_bytes());
        }
        /// An entity or model block on 16 bytes, as the title's are.
        #[repr(C, align(16))]
        struct Block([u8; 0x200]);
        let mut arena = vec![0u8; 0x0ac0_0000];
        let base = arena.as_ptr() as u64;
        let (ped_idx, other_idx, veh_idx) = (2usize, 5usize, 3usize);
        let ped_handle: u32 = 0x0046_0000 | ped_idx as u32;
        let other_handle: u32 = 0x0046_0000 | other_idx as u32;
        let veh_handle: u32 = 0x0444_0000 | veh_idx as u32;
        let mut peds = vec![0u8; 8 * 0x100];
        let mut ped_flags = vec![0u8; 8 * 4];
        let mut ped_pool = vec![0u8; 0x40];
        let player = peds.as_ptr() as u64 + (ped_idx * 0x100) as u64;
        let mut veh = Box::new(Block([0; 0x200]));
        let veh_ptr = veh.0.as_ptr() as u64;
        let mut model = Box::new(Block([0; 0x200]));
        let model_ptr = model.0.as_ptr() as u64;
        let ped_stride = 0x50usize;
        let mut ped_map = vec![0xffffu16; 8 * ped_stride];
        let mut ped_pools = vec![0u64; ped_stride * 2];
        let mut comp46 = vec![0u8; 2 * 0xe00];
        let mut comp47 = vec![0u8; 3 * 0x900];
        let (reg_stride, seat_slot) = (0x10usize, 0x07usize);
        let mut reg_map = vec![0xffffu16; 8 * reg_stride];
        let mut reg_pools = vec![0u64; reg_stride * 2];
        let mut seats = vec![0u8; 2 * 0x100];

        peds[ped_idx * 0x100 + 0x30] = ENTITY_TYPE_PED;
        put32(&mut peds, ped_idx * 0x100 + 0x9c, ped_handle);
        put32(&mut ped_flags, ped_idx * 4, 0x8000_0000 | (ped_handle & 0x07fe_0000));
        peds[other_idx * 0x100 + 0x30] = ENTITY_TYPE_PED;
        put32(&mut peds, other_idx * 0x100 + 0x9c, other_handle);
        put32(&mut ped_flags, other_idx * 4, 0x8000_0000 | (other_handle & 0x07fe_0000));
        // The vehicle: type at +0x30, handle at +0x9c (its model at +0x20 below).
        veh.0[0x30] = ENTITY_TYPE_VEHICLE;
        put32(&mut veh.0, 0x9c, veh_handle);
        put64(&mut ped_pool, 0x00, peds.as_ptr() as u64);
        put32(&mut ped_pool, 0x08, 0x100);
        put64(&mut ped_pool, 0x28, ped_flags.as_ptr() as u64);
        put32(&mut ped_pool, 0x30, 0x8000_0000);
        put64(&mut arena, PED_POOL as usize, ped_pool.as_ptr() as u64);
        put32(&mut arena, PED_COMP_STRIDE as usize, ped_stride as u32);
        put64(&mut arena, PED_COMP_MAP as usize, ped_map.as_ptr() as u64);
        put64(&mut arena, PED_COMP_POOLS as usize, ped_pools.as_ptr() as u64);
        ped_map[ped_idx * ped_stride + PED_COMP_VEH_ALT] = 1;
        ped_pools[PED_COMP_VEH_ALT * 2] = comp46.as_ptr() as u64;
        ped_pools[PED_COMP_VEH_ALT * 2 + 1] = 0xe00;
        ped_map[ped_idx * ped_stride + PED_COMP_VEHICLE] = 2;
        ped_pools[PED_COMP_VEHICLE * 2] = comp47.as_ptr() as u64;
        ped_pools[PED_COMP_VEHICLE * 2 + 1] = 0x900;
        let reg = (GLOBAL_COMP_REGISTRY + 2 * GLOBAL_COMP_REG_STRIDE) as usize;
        put32(&mut arena, reg + 0x14, reg_stride as u32);
        arena[reg + VEH_SEAT_COMP_SLOT_OFF as usize] = seat_slot as u8;
        put64(&mut arena, reg + 0x20, reg_map.as_ptr() as u64);
        put64(&mut arena, reg + 0x30, reg_pools.as_ptr() as u64);
        reg_map[veh_idx * reg_stride + seat_slot] = 1;
        reg_pools[seat_slot * 2] = seats.as_ptr() as u64;
        reg_pools[seat_slot * 2 + 1] = 0x100;
        let (c47, seat_mgr) = (2 * 0x900, 0x100 + 0x40);

        // On foot, and no player.
        assert_eq!(seat_of(base, 0), Seat::None);
        assert_eq!(seat_of(base, player), Seat::None);
        // In the driver's seat.
        put32(&mut comp47, c47 + 0x10, PED_IN_VEHICLE_BIT);
        put64(&mut comp47, c47 + 0x898, veh_ptr);
        seats[seat_mgr] = 1;
        put32(&mut seats, seat_mgr + 0x44 + 4, ped_handle);
        assert_eq!(seat_of(base, player), Seat::Driver);
        // A car (kind 0) or a bike (7) stays driven; a helicopter (5) is an aircraft.
        put64(&mut veh.0, 0x20, model_ptr);
        model.0[0x99] = MODEL_TYPE_VEHICLE;
        for (kind, seat) in [(0, Seat::Driver), (7, Seat::Driver), (5, Seat::AircraftPilot), (0, Seat::Driver)] {
            put32(&mut model.0, VEH_MODEL_TYPE_OFF as usize, kind);
            assert_eq!(seat_of(base, player), seat, "vehicle kind {kind}");
        }
        // Someone else drives.
        put32(&mut seats, seat_mgr + 0x44 + 4, other_handle);
        assert_eq!(seat_of(base, player), Seat::Passenger);
        // Got out: the vehicle is remembered, the bit is gone.
        put32(&mut seats, seat_mgr + 0x44 + 4, ped_handle);
        put32(&mut comp47, c47 + 0x10, 0x2000);
        assert_eq!(seat_of(base, player), Seat::None);
        // The fallback component (`0x46`), with the entity pools' ped entry in
        // place of the ped pool: driving again.
        put32(&mut comp47, c47 + 0x10, 0);
        comp46[0xe00 + 0xdb2] = 1;
        put64(&mut comp46, 0xe00 + 0xda0, veh_ptr);
        put64(&mut arena, PED_POOL as usize, 0);
        put64(&mut arena, ENTITY_POOL_PED as usize, ped_pool.as_ptr() as u64);
        assert_eq!(seat_of(base, player), Seat::Driver);
    }
}
