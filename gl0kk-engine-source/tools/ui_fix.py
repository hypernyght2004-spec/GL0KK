# ui_fix.py (2026-12-06, the owner 14:21-14:23): the game's pipelines made while GL0KK's launcher shows their count in
# its own window, the game's window shown only once they are made (as GL0KK 1.3 did with Classic), and F1 in the
# game opening GL0KK's menu. Applied by engine_build.py after brand.py and fg_fix.py, to both flavours (the places
# are the same in both). Nothing changes without the switches GL0KK's launcher sets:
#  - GL0KK_START_HIDDEN=1: the title's first top-level window is made without WS_VISIBLE and kept hidden (larp-hle's
#    lifecycle.rs: its CreateWindowExW/A, and its window procedure takes the show out of WM_WINDOWPOSCHANGING) until
#    the launcher posts WM_APP+0x4E to it; the swap chain is made for it while it is hidden (larp-gpu's host.rs,
#    title_window). On standard output: "gl0kk-window <handle>"; "gl0kk-activated" when the hidden window was made the
#    active one (the title asks for the front; the launcher may take the keyboard back); for each batch of pipelines being made (the one the
#    title is held at its menu for, and later ones of 10 or more) "gl0kk-progress <made> <of> <1: from the cache,
#    0: compiled>" in place of the layer's panel at the top of the picture, "gl0kk-progress-done" at its end;
#    "gl0kk-ready <made>" once the title gets its input (larp-gpu's pipeline\make.rs). If the launcher
#    (GL0KK_LAUNCHER_PID) ends while the window is hidden, the window is shown.
#  - GL0KK_LAUNCHER_KEYS=1 (the owner 14:56: "Beide raus, nichts mehr von Larp"): F1 in the game's window lets the
#    launcher come to the front, lets the cursor go and says "gl0kk-key F1" on standard output, as VIctory's
#    victory-hle does for GL0KK's launcher (a launcher that reads the keyboard itself, from outside the game, is a
#    keylogger's pattern to antivirus programs); the layer's menu (F10, the pads' View+Menu and LB+RB+View) and its
#    performance panel (F9, GL0KK_PERF_OVERLAY) are not opened (larp-hle's gameinput.rs, larp-gpu's overlay\perf.rs).
# (The first version of this script made the engine's own window hidden, host.rs make_window: the title makes its
# own window, so that one is only a stand-in that is not used.)
#   python ui_fix.py <src>
import os, sys

src = sys.argv[1]


class Source:
    def __init__(self, *parts):
        self.path = os.path.join(src, *parts)
        raw = open(self.path, 'rb').read()
        self.nl = '\r\n' if b'\r\n' in raw else '\n'
        self.text = raw.decode('utf-8').replace('\r\n', '\n')
        self.name = parts[-1]

    def once(self, anchor):
        n = self.text.count(anchor)
        if n != 1:
            sys.exit('ui_fix: %s hat "%s" %d mal' % (self.name, anchor.strip()[:70], n))
        return self.text.index(anchor)

    def replace(self, old, new, count=1):
        n = self.text.count(old)
        if n != count:
            sys.exit('ui_fix: %s hat "%s" %d mal (erwartet %d)' % (self.name, old.strip()[:70], n, count))
        self.text = self.text.replace(old, new)

    def line_at(self, i):
        start = self.text.rfind('\n', 0, i) + 1
        end = self.text.find('\n', start)
        return start, end

    def indent_of(self, start, end):
        line = self.text[start:end]
        return line[:len(line) - len(line.lstrip())]

    def insert_before(self, anchor, lines):
        start, end = self.line_at(self.once(anchor))
        indent = self.indent_of(start, end)
        block = ''.join((indent + l if l else '') + '\n' for l in lines)
        self.text = self.text[:start] + block + self.text[start:]

    def insert_after_next(self, anchor, expect_next, lines):
        # `lines` after the line that follows the one holding `anchor` (which must hold `expect_next`), indented as it
        start, end = self.line_at(self.once(anchor))
        nstart, nend = end + 1, self.text.find('\n', end + 1)
        if expect_next not in self.text[nstart:nend]:
            sys.exit('ui_fix: %s: nach "%s" kommt nicht "%s"' % (self.name, anchor.strip()[:50], expect_next))
        indent = self.indent_of(nstart, nend)
        block = ''.join((indent + l if l else '') + '\n' for l in lines)
        self.text = self.text[:nend + 1] + block + self.text[nend + 1:]

    def replace_line(self, anchor, lines):
        # the line holding `anchor` replaced by `lines`, indented as it was
        start, end = self.line_at(self.once(anchor))
        indent = self.indent_of(start, end)
        block = '\n'.join((indent + l if l else '') for l in lines)
        self.text = self.text[:start] + block + self.text[end:]

    def save(self):
        open(self.path, 'wb').write(self.text.replace('\n', self.nl).encode('utf-8'))


lib = Source('crates', 'larp-gpu', 'src', 'lib.rs')
host = Source('crates', 'larp-gpu', 'src', 'host.rs')
make = Source('crates', 'larp-gpu', 'src', 'pipeline', 'make.rs')
life = Source('crates', 'larp-hle', 'src', 'modules', 'lifecycle.rs')
pad = Source('crates', 'larp-hle', 'src', 'modules', 'gameinput.rs')
perf = Source('crates', 'larp-gpu', 'src', 'overlay', 'perf.rs')
done = ['HELD_HIDDEN' in lib.text, 'HELD_HIDDEN' in host.text, 'gl0kk-progress' in make.text, 'held_style' in life.text,
        'launcher_keys' in pad.text, 'launcher_keys' in perf.text]
if all(done):
    print('ui_fix: schon drin')
    sys.exit(0)
if any(done):
    sys.exit('ui_fix: nur teilweise drin %s, Quellen erst frisch auschecken' % done)

# larp-gpu: the window held hidden, known to the swap chain's search for the title's window.
lib.replace('pub use host::{alt_enter, ', 'pub use host::{HELD_HIDDEN, launcher_keys, start_hidden, alt_enter, ')
host.replace('&& IsWindowVisible(hwnd).as_bool()',
             '&& (IsWindowVisible(hwnd).as_bool() || hwnd.0 as usize == HELD_HIDDEN.load(Ordering::Acquire))')
host.insert_before('/// A visible top-level window of this process: the one the title made, if', [
    "/// GL0KK: the title's window that GL0KK's launcher keeps hidden while the title's pipelines are made",
    "/// (`GL0KK_START_HIDDEN=1`, larp-hle's lifecycle.rs) until it shows it; 0 if none. [`title_window`] takes it",
    "/// while it is hidden, so that the swap chain is made for it.",
    "pub static HELD_HIDDEN: std::sync::atomic::AtomicUsize = std::sync::atomic::AtomicUsize::new(0);",
    "",
    "/// GL0KK: whether GL0KK's launcher started the game with its window hidden (`GL0KK_START_HIDDEN=1`).",
    "pub fn start_hidden() -> bool {",
    "    static ON: std::sync::OnceLock<bool> = std::sync::OnceLock::new();",
    '    *ON.get_or_init(|| std::env::var("GL0KK_START_HIDDEN").is_ok_and(|v| v.trim() == "1"))',
    "}",
    "",
    "/// GL0KK: `GL0KK_LAUNCHER_KEYS=1` (set by GL0KK's launcher): F1 in the title's window opens the launcher's menu",
    "/// (larp-hle's lifecycle.rs); the layer's own menu (F10, the pads' chord) and performance panel (F9) are not",
    "/// opened: GL0KK shows its own.",
    "pub fn launcher_keys() -> bool {",
    "    static ON: std::sync::OnceLock<bool> = std::sync::OnceLock::new();",
    '    *ON.get_or_init(|| std::env::var("GL0KK_LAUNCHER_KEYS").is_ok_and(|v| v.trim() == "1"))',
    "}",
    "",
])
# larp-gpu: the performance panel not shown from the start for GL0KK's launcher (its own overlay shows the numbers),
# and F9 does nothing for it (the title still does not get the key). Up to v1.1.12 the panel read its switch in one
# line and larp-hle's gameinput.rs toggled it on F9; from v1.2.0 (sizes small, medium and off) perf.rs reads the
# switch for its start size and takes F9 itself (`key`, from gameinput.rs and from its own poll while the title does
# not ask for input): both there (GL0KK 1.4.5).
if 'pub fn key(held: bool) {' in perf.text:
    perf.replace('    let start = match std::env::var("GL0KK_PERF_OVERLAY").unwrap_or_default().trim().to_ascii_lowercase().as_str() {',
                 '    // GL0KK: not shown from the start for GL0KK\'s launcher, whose own overlay shows the numbers (`launcher_keys`).\n'
                 '    let asked = if crate::host::launcher_keys() { String::new() } else { std::env::var("GL0KK_PERF_OVERLAY").unwrap_or_default() };\n'
                 '    let start = match asked.trim().to_ascii_lowercase().as_str() {')
    perf.replace('pub fn key(held: bool) {\n',
                 'pub fn key(held: bool) {\n'
                 '    // GL0KK: not for GL0KK\'s launcher, whose own overlay shows the numbers (`launcher_keys`).\n'
                 '    if crate::host::launcher_keys() {\n'
                 '        return;\n'
                 '    }\n')
else:
    perf.replace('    let on = std::env::var("GL0KK_PERF_OVERLAY").is_ok_and(',
                 '    // GL0KK: not for GL0KK\'s launcher, whose own overlay shows the numbers (`launcher_keys`).\n'
                 '    let on = !crate::host::launcher_keys() && std::env::var("GL0KK_PERF_OVERLAY").is_ok_and(')
    # larp-hle: F9 does nothing for GL0KK's launcher; the title still does not get it.
    pad.replace('    if HELD.swap(held, Ordering::Relaxed) != held && held {\n        larp_gpu::overlay::perf::toggle();',
                '    // GL0KK: not for GL0KK\'s launcher, whose own overlay shows the numbers (`larp_gpu::launcher_keys`).\n'
                '    if HELD.swap(held, Ordering::Relaxed) != held && held && !larp_gpu::launcher_keys() {\n'
                '        larp_gpu::overlay::perf::toggle();')
# larp-hle: F10 (and the pads' chord for the menu) does nothing for GL0KK's launcher; the title still does not get it.
pad.insert_before('let pad_pressed = pads.iter().flatten().any(PadState::pressed);', [
    "// GL0KK: started by GL0KK's launcher, F10 and the pads' chord open nothing: its own menu is F1",
    "// (lifecycle.rs, `larp_gpu::launcher_keys`).",
    "if larp_gpu::launcher_keys() {",
    "    held &= !menu::TOGGLE;",
    "}",
])

# larp-gpu: the count of a batch being made goes to GL0KK's launcher in place of the layer's panel at the top of the
# picture (the launcher shows it in its own window while the title's is hidden, later in a panel of its own over
# the game), the end of the batch too; and the end of the hold.
make.replace_line('crate::overlay::show_at_top(progress_panel(made, of, loading_cache));', [
    "// GL0KK: started by GL0KK's launcher, the count goes to it (its bar while the title's window is hidden, then a",
    "// panel of its own over the game) in place of this panel.",
    "if crate::host::start_hidden() {",
    "    use std::io::Write;",
    "    let mut out = std::io::stdout().lock();",
    '    let _ = writeln!(out, "gl0kk-progress {made} {of} {}", u8::from(loading_cache));',
    "    let _ = out.flush();",
    "} else {",
    "    crate::overlay::show_at_top(progress_panel(made, of, loading_cache));",
    "}",
])
make.replace_line('crate::overlay::hide_top();', [
    "if crate::host::start_hidden() {",
    "    use std::io::Write;",
    "    let mut out = std::io::stdout().lock();",
    '    let _ = writeln!(out, "gl0kk-progress-done");',
    "    let _ = out.flush();",
    "} else {",
    "    crate::overlay::hide_top();",
    "}",
])
make.insert_after_next('"pipelines: every queued one is made, the title gets its input"', ');', [
    "// GL0KK: GL0KK's launcher shows the title's window now (at the first start it asks first).",
    "if crate::host::start_hidden() {",
    "    use std::io::Write;",
    "    let mut out = std::io::stdout().lock();",
    '    let _ = writeln!(out, "gl0kk-ready {made}");',
    "    let _ = out.flush();",
    "}",
])

# larp-hle: the title's window made hidden and kept so, shown when the launcher says; F1 for the launcher's menu.
life.replace('    let (x, y, width, height) = fit(parent, x, y, width, height);\n',
             '    let (x, y, width, height) = fit(parent, x, y, width, height);\n'
             '    let (style, held) = held_style(parent, style);\n', count=2)
life.replace('    hook(hwnd);\n    hwnd\n}',
             '    hook(hwnd);\n    if held {\n        hold(hwnd);\n    }\n    hwnd\n}', count=2)
life.insert_before('extern "system" fn window_proc(', [
    "/// GL0KK: what GL0KK's launcher posts to the title's window it keeps hidden ([`held_style`]): show it.",
    "const WM_APP_SHOW: u32 = 0x8000 + 0x4E;",
    "",
    "/// GL0KK: with `GL0KK_START_HIDDEN=1` (set by GL0KK's launcher, which shows the count of the pipelines being made",
    "/// in its own window and the game once they are made), the title's first top-level window is made without",
    "/// `WS_VISIBLE`; the second value says that it is to be held hidden ([`hold`]).",
    "fn held_style(parent: HWND, style: u32) -> (u32, bool) {",
    "    static TAKEN: AtomicBool = AtomicBool::new(false);",
    "    if !parent.is_null() || !larp_gpu::start_hidden() || TAKEN.swap(true, Ordering::Relaxed) {",
    "        return (style, false);",
    "    }",
    "    (style & !wm::WS_VISIBLE, true)",
    "}",
    "",
    "/// GL0KK: `hwnd` kept hidden until the launcher posts [`WM_APP_SHOW`] (the title's own show is taken out of",
    "/// `WM_WINDOWPOSCHANGING`, [`gl0kk_message`]); its handle said on standard output. If the launcher",
    "/// (`GL0KK_LAUNCHER_PID`) ends while the window is still hidden, the window is shown.",
    "fn hold(hwnd: HWND) {",
    "    if hwnd.is_null() {",
    "        return;",
    "    }",
    "    larp_gpu::HELD_HIDDEN.store(hwnd as usize, Ordering::Release);",
    '    tell_launcher(&format!("gl0kk-window {}", hwnd as usize));',
    '    tracing::info!("window: hidden until GL0KK\'s launcher shows it");',
    "    // Already the active window (made so as it was made): the launcher may take the keyboard back, as on",
    "    // WM_ACTIVATE ([`gl0kk_message`]).",
    "    // SAFETY: plain calls.",
    "    unsafe {",
    "        if wm::GetForegroundWindow() == hwnd {",
    "            wm::AllowSetForegroundWindow(wm::ASFW_ANY);",
    '            tell_launcher("gl0kk-activated");',
    "        }",
    "    }",
    '    let Some(pid) = std::env::var("GL0KK_LAUNCHER_PID").ok().and_then(|v| v.trim().parse::<u32>().ok()) else {',
    "        return;",
    "    };",
    "    let at = hwnd as usize;",
    '    let _ = std::thread::Builder::new().name("gl0kk-launcher-watch".into()).spawn(move || {',
    "        use windows_sys::Win32::Foundation::CloseHandle;",
    "        use windows_sys::Win32::System::Threading::{INFINITE, OpenProcess, PROCESS_SYNCHRONIZE, WaitForSingleObject};",
    "        // SAFETY: a handle of the launcher's process to wait on, closed after; a post to our window.",
    "        unsafe {",
    "            let launcher = OpenProcess(PROCESS_SYNCHRONIZE, 0, pid);",
    "            if launcher.is_null() {",
    "                return;",
    "            }",
    "            WaitForSingleObject(launcher, INFINITE);",
    "            CloseHandle(launcher);",
    "            if larp_gpu::HELD_HIDDEN.load(Ordering::Acquire) == at {",
    '                tracing::warn!("window: GL0KK\'s launcher ended while the window was hidden; it is shown");',
    "                wm::PostMessageW(at as HWND, WM_APP_SHOW, 0, 0);",
    "            }",
    "        }",
    "    });",
    "}",
    "",
    "/// GL0KK: a line for GL0KK's launcher on standard output.",
    "fn tell_launcher(line: &str) {",
    "    use std::io::Write;",
    "    let mut out = std::io::stdout().lock();",
    '    let _ = writeln!(out, "{line}");',
    "    let _ = out.flush();",
    "}",
    "",
    "/// GL0KK: the title window's messages that are GL0KK's launcher's, before anything else sees them: the show it",
    "/// posts, the title's own show and activation while the window is held hidden (taken out), F1",
    "/// (`larp_gpu::launcher_keys`). `Some`: handled.",
    "fn gl0kk_message(hwnd: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> Option<LRESULT> {",
    "    let held = larp_gpu::HELD_HIDDEN.load(Ordering::Acquire);",
    "    if message == WM_APP_SHOW {",
    "        if held != 0 && held == hwnd as usize {",
    "            larp_gpu::HELD_HIDDEN.store(0, Ordering::Release);",
    "            // SAFETY: plain calls on this window, on its own thread.",
    "            unsafe {",
    "                wm::ShowWindow(hwnd, wm::SW_SHOW);",
    "                wm::SetForegroundWindow(hwnd);",
    "            }",
    '            tracing::info!("window: shown by GL0KK\'s launcher");',
    "        }",
    "        return Some(0);",
    "    }",
    "    if message == wm::WM_WINDOWPOSCHANGING && held != 0 && held == hwnd as usize && lparam != 0 {",
    "        // SAFETY: the WINDOWPOS the system passes with this message, ours to change before the move: not shown, not",
    "        // made the active window (the launcher keeps the keyboard while it shows the count).",
    "        unsafe {",
    "            let pos = lparam as *mut wm::WINDOWPOS;",
    "            (*pos).flags = ((*pos).flags & !wm::SWP_SHOWWINDOW) | wm::SWP_NOACTIVATE;",
    "        }",
    "        return None;",
    "    }",
    "    // Made the active window while hidden (the title asks for the front as it makes its window): the launcher, which",
    "    // shows the count, may take the keyboard back; the title still sees the message.",
    "    if message == wm::WM_ACTIVATE && held != 0 && held == hwnd as usize && wparam & 0xFFFF != 0 {",
    "        // SAFETY: a plain call: any process may take the front until the next input.",
    "        unsafe { wm::AllowSetForegroundWindow(wm::ASFW_ANY) };",
    '        tell_launcher("gl0kk-activated");',
    "        return None;",
    "    }",
    "    // F1, its first press (a held key repeats: bit 30).",
    "    if message == wm::WM_KEYDOWN && wparam == 0x70 && lparam & (1 << 30) == 0 && larp_gpu::launcher_keys() {",
    "        // SAFETY: plain calls: any process may take the front until the next input (the launcher's menu), the",
    "        // cursor is let go.",
    "        unsafe {",
    "            wm::AllowSetForegroundWindow(wm::ASFW_ANY);",
    "            wm::ClipCursor(std::ptr::null());",
    "        }",
    '        tell_launcher("gl0kk-key F1");',
    "        return Some(0);",
    "    }",
    "    // GL0KK 1.4.2: no mouse pointer over the game's picture (it stayed until a click took the mouse, with a pad",
    "    // for good): hidden over the window's client area (HTCLIENT), but not on the world map, whose mouse needs it,",
    "    // nor in the engine's own menu, and only while the game is in front (behind another window it shows, to",
    "    // click into the game).",
    "    if message == wm::WM_SETCURSOR",
    "        && lparam & 0xFFFF == 1",
    "        && larp_gpu::launcher_keys()",
    "        // SAFETY: a plain call.",
    "        && unsafe { wm::GetForegroundWindow() } == hwnd",
    "        && !crate::mapmouse::is_map_active()",
    "        && !crate::settings::is_open()",
    "    {",
    "        // SAFETY: a plain call on this window's own thread.",
    "        unsafe { wm::SetCursor(std::ptr::null_mut()) };",
    "        return Some(1);",
    "    }",
    "    // Made the active window again (shown, back from GL0KK's menu, Alt+Tab): the pointer is put where it is, so that",
    "    // the window is asked for its pointer (above) without the mouse having to move first.",
    "    if message == wm::WM_ACTIVATE && wparam & 0xFFFF != 0 && wparam >> 16 & 0xFFFF == 0 && larp_gpu::launcher_keys() {",
    "        // SAFETY: plain calls; the pointer stays where it is.",
    "        unsafe {",
    "            let mut at = windows_sys::Win32::Foundation::POINT { x: 0, y: 0 };",
    "            if wm::GetCursorPos(&mut at) != 0 {",
    "                wm::SetCursorPos(at.x, at.y);",
    "            }",
    "        }",
    "        return None;",
    "    }",
    "    None",
    "}",
    "",
])
life.insert_before('// A user close (close button, Alt+F4, window or taskbar menu); a', [
    "// GL0KK: the window kept hidden for GL0KK's launcher, and F1 for its menu ([`gl0kk_message`]).",
    "if let Some(done) = gl0kk_message(hwnd, message, wparam, lparam) {",
    "    return done;",
    "}",
])

for s in (lib, host, make, life, pad, perf):
    s.save()
print('ui_fix: lifecycle.rs (Fenster versteckt bis zum Zeigen, F1), host.rs (title_window, launcher_keys), make.rs '
      '(gl0kk-progress statt Larps Leiste, gl0kk-ready), gameinput.rs (F9, F10 aus), perf.rs (Panel aus), lib.rs')
