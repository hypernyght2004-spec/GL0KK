#!/usr/bin/env python3
# perf_fix.py [--check] <checkout>: GL0KK 1.4.6's engine changes for speed (2026-12-07, the owner at 13:27: "Ja, macht
# das alles"), applied after ui_fix.py (engine_build.py --perf):
#  1. Host lists with nothing for the card are left out of their submission, after VGLALALA's ReVictory-RDNA3
#     (GPL-3.0): its v3.2 change f4643bdc ("Leave out host lists with nothing for the card: +6.5% average fps", PR #95)
#     with its two fixes, b3329437 (a list of the title's barriers alone runs) and 7fa3d9b9 (the layer's own lists
#     run: the present's copy). GL0KK's version marks a list at every place that records a command for the card into
#     it: HostList::rec / rec7 there in place of the bare D3D12 list (draws, dispatches, mesh dispatches, indirect
#     executions and their clamp, copies, clears, resolves, barriers, queries, the upscalers' dispatches through FSR's
#     and DLSS's runtimes, frame generation's copies, ray tracing's work, the sharpening pass, the twins of depth
#     textures), and leaves out lists of the title's own submissions only (Host::execute_late: late and not own).
#     Off with GL0KK_SKIP_EMPTY_LISTS=0. The places were found by target\claude\gl0kk-engine\audit149.py and
#     refs149.py (every recording call, cast and reference of a host list's D3D12 list in larp-gpu).
#  2. FSR (the AMD build: where GL0KK_FSR_VERSION is read): a version GL0KK_FSR_VERSION pins that the runtime refuses
#     leaves the title's upscaling on: the runtime's own pick is asked for once more, without the pin (GL0KK 1.4.6
#     pins 3.1 on Radeon cards before the RX 9000).
# Every rule must match as said (the counts of the engine of GL0KK 1.4.5, or at least one where a version may differ);
# all files are checked in memory first, and nothing is written if one rule fails. --check: only check and report.
import os, re, sys

CHECK = '--check' in sys.argv
ARGS = [a for a in sys.argv[1:] if a != '--check']
ROOT = ARGS[0]
GPU = os.path.join(ROOT, 'crates', 'larp-gpu', 'src')
files, nls, errors, notes = {}, {}, [], []


def load(name):
    if name not in files:
        with open(os.path.join(GPU, name), encoding='utf-8', newline='') as f:
            s = f.read()
        nls[name] = '\r\n' if '\r\n' in s else '\n'
        files[name] = s.replace('\r\n', '\n')
    return files[name]


def fail(msg):
    errors.append(msg)


METHODS = ('ResourceBarrier|Barrier|DrawInstanced|DrawIndexedInstanced|Dispatch|DispatchMesh|DispatchRays|ExecuteIndirect|'
           'CopyResource|CopyBufferRegion|CopyTextureRegion|CopyTiles|ResolveSubresource|ResolveSubresourceRegion|'
           'ClearRenderTargetView|ClearDepthStencilView|ClearUnorderedAccessViewUint|ClearUnorderedAccessViewFloat|'
           'WriteBufferImmediate|BeginQuery|EndQuery|ResolveQueryData|SetPredication|DiscardResource|'
           'BuildRaytracingAccelerationStructure|CopyRaytracingAccelerationStructure|'
           'EmitRaytracingAccelerationStructurePostbuildInfo|AtomicCopyBufferUINT|AtomicCopyBufferUINT64|BeginRenderPass|'
           'EndRenderPass|ExecuteBundle')
RULES = {
    # a recording call on a host list's D3D12 list
    'call': (re.compile(r'(?<![\w.])(list|l|self)\.list(\s*\.\s*(?:' + METHODS + r')\s*\()'), r'\1.rec()\2'),
    # the list as ID3D12GraphicsCommandList7 for a barrier (crate::barriers::record)
    'list7': (re.compile(r'&\s*(list|self|l)\.list7\b'), r'\1.rec7()'),
    # the list handed on to code that records into it (&list.list)
    'ref': (re.compile(r'&\s*(list|self|l)\.list\b(?!\s*[.\w(\[])'), r'\1.rec()'),
    # the list cast to a newer interface to record into it
    'cast': (re.compile(r'(?<![\w.])(list|l|self)\.list(\s*\.\s*cast\s*::\s*<\s*ID3D12GraphicsCommandList\d+\s*>)'), r'\1.rec()\2'),
    # the list handed to a runtime that records into it (FSR's, DLSS's)
    'raw': (re.compile(r'(?<![\w.])(list|l|self)\.list(\s*\.\s*as_raw\s*\(\s*\))'), r'\1.rec()\2'),
}


def body_span(s, start):
    """(open, close) of the braces of the item whose signature starts at `start`: strings, raw strings, chars and
    comments skipped."""
    i = s.index('{', start)
    depth, j, n = 0, i, len(s)
    while j < n:
        c = s[j]
        if s.startswith('//', j):
            k = s.find('\n', j)
            j = n if k < 0 else k
            continue
        if s.startswith('/*', j):
            d, j = 1, j + 2
            while j < n and d:
                if s.startswith('/*', j):
                    d, j = d + 1, j + 2
                elif s.startswith('*/', j):
                    d, j = d - 1, j + 2
                else:
                    j += 1
            continue
        m = re.match(r'b?r(#*)"', s[j:j + 12])
        if m and (j == 0 or not (s[j - 1].isalnum() or s[j - 1] == '_')):
            end = s.find('"' + m.group(1), j + len(m.group(0)))
            j = end + 1 + len(m.group(1))
            continue
        if c == '"':
            j += 1
            while j < n and s[j] != '"':
                j += 2 if s[j] == '\\' else 1
            j += 1
            continue
        if c == "'":
            if s.startswith('\\', j + 1):
                j = s.find("'", j + 3) + 1
                continue
            if j + 2 < n and s[j + 2] == "'":
                j += 3
                continue
            j += 1
            continue
        if c == '{':
            depth += 1
        elif c == '}':
            depth -= 1
            if depth == 0:
                return i, j
        j += 1
    raise ValueError('no end of item')


def in_fn(name, sig, wants):
    """The rules `wants` ({rule: count, ...}; a count '+' is at least one) applied inside the one function whose
    signature matches regex `sig`."""
    s = load(name)
    hits = list(re.finditer(sig, s))
    if len(hits) != 1:
        return fail('%s: Signatur %r %d-mal gefunden, erwartet 1' % (name, sig, len(hits)))
    a, b = body_span(s, hits[0].end())
    body = s[a:b + 1]
    done = []
    for rule, want in wants.items():
        pat, rep = RULES[rule]
        body, n = pat.subn(rep, body)
        if (want == '+' and n < 1) or (want != '+' and n != want):
            fail('%s %s: Regel %s %d-mal, erwartet %s' % (name, sig, rule, n, want))
        done.append('%s %d' % (rule, n))
    files[name] = s[:a] + body + s[b + 1:]
    notes.append('%s %s: %s' % (name, re.sub(r'\\[sb]\*?|\\\(|\(\?:[^)]*\)', '', sig)[:40], ', '.join(done)))


def once(name, old, new, what):
    s = load(name)
    n = s.count(old)
    if n != 1:
        return fail('%s: %s: Anker %d-mal gefunden, erwartet 1' % (name, what, n))
    files[name] = s.replace(old, new)
    notes.append('%s: %s' % (name, what))


def regex_once(name, pat, rep, what):
    s = load(name)
    hits = len(re.findall(pat, s))
    if hits != 1:
        return fail('%s: %s: Anker %d-mal gefunden, erwartet 1' % (name, what, hits))
    files[name] = re.sub(pat, rep, s)
    notes.append('%s: %s' % (name, what))


def after_line(name, anchor, lines, what):
    """`lines` inserted after the one line holding `anchor`, indented as it is."""
    s = load(name)
    rows = s.split('\n')
    at = [i for i, r in enumerate(rows) if anchor in r]
    if len(at) != 1:
        return fail('%s: %s: Zeile %d-mal gefunden, erwartet 1' % (name, what, len(at)))
    ind = re.match(r'[ \t]*', rows[at[0]]).group(0)
    rows[at[0] + 1:at[0] + 1] = [ind + l if l else l for l in lines]
    files[name] = '\n'.join(rows)
    notes.append('%s: %s' % (name, what))


# ---- 1. host lists with nothing for the card ------------------------------------------------------------------
CREDIT = "after VGLALALA's ReVictory-RDNA3, GPL-3.0"
after_line('host.rs', '    dirty: std::sync::atomic::AtomicBool,', [
    '/// GL0KK 1.4.6 (%s): a command for the card was recorded into the list since it' % CREDIT,
    '/// was opened ([`HostList::rec`]): it is sent even when [`HostList::untouched`] ([`HostList::skippable`]).',
    'must_run: std::sync::atomic::AtomicBool,'], 'Feld must_run')
after_line('host.rs', 'dirty: std::sync::atomic::AtomicBool::new(lease.is_some()),',
           ['must_run: std::sync::atomic::AtomicBool::new(false),'], 'must_run beim Anlegen')
after_line('host.rs', 'self.dirty.store(false, Ordering::Relaxed);',
           ['self.must_run.store(false, Ordering::Relaxed);'], 'must_run in clear()')
s = load('host.rs')
m = list(re.finditer(r'\n    pub\(crate\) fn untouched\(&self\) -> bool \{', s))
if len(m) != 1:
    fail('host.rs: fn untouched %d-mal gefunden, erwartet 1' % len(m))
else:
    a, b = body_span(s, m[0].start() + 1)
    files['host.rs'] = s[:b + 1] + '''

    /// GL0KK 1.4.6: the list's D3D12 list, to record a command for the card into it: the list is sent then
    /// ([`HostList::skippable`]). Every place that records into a host list takes it here (`perf_fix.py`).
    #[inline(always)]
    pub(crate) fn rec(&self) -> &ID3D12GraphicsCommandList {
        self.must_run.store(true, Ordering::Relaxed);
        &self.list
    }

    /// As [`HostList::rec`], the list as `ID3D12GraphicsCommandList7` for a barrier (`crate::barriers`).
    #[inline(always)]
    pub(crate) fn rec7(&self) -> &ID3D12GraphicsCommandList7 {
        self.must_run.store(true, Ordering::Relaxed);
        &self.list7
    }

    /// GL0KK 1.4.6: the list is sent even with nothing for the card in it (the title's queries: their answers
    /// come from the list's run).
    pub(crate) fn must_run(&self) {
        self.must_run.store(true, Ordering::Relaxed);
    }

    /// GL0KK 1.4.6, %s (its v3.2, f4643bdc, with the fixes of
    /// b3329437 and 7fa3d9b9): whether the list can be left out of its submission as it holds nothing for the
    /// card. No command for the card was recorded into it ([`HostList::rec`]), it defers no step and names no
    /// texture ([`HostList::untouched`]), and it holds no layouts of title barriers, twins, hudless copy or reads
    /// of constants copied on the card. D3D12 lists inherit no state, so the card runs the same work without the
    /// list's start and end (about 6 us each on an RX 7900 XTX by ReVictory's measurement, 290 such lists a
    /// frame: +6.5 %% fps). For the title's own submissions only (the caller's test). Off with
    /// GL0KK_SKIP_EMPTY_LISTS=0, and while the profiler reads lists' timestamps (`crate::cardzones::on`).
    pub(crate) fn skippable(&self) -> bool {
        static ON: OnceLock<bool> = OnceLock::new();
        *ON.get_or_init(|| {
            let on = std::env::var("GL0KK_SKIP_EMPTY_LISTS").map_or(true, |v| v.trim() != "0");
            tracing::info!(on, "host lists with nothing for the card left out of the title's submissions (GL0KK_SKIP_EMPTY_LISTS)");
            on
        }) && !self.must_run.load(Ordering::Relaxed)
            && !crate::cardzones::on()
            && self.hudless.load(Ordering::Relaxed) == 0
            && self.untouched()
            && self.entries.lock().unwrap_or_else(|e| e.into_inner()).is_empty()
            && self.twins.lock().unwrap_or_else(|e| e.into_inner()).is_empty()
            && self.card_reads.lock().unwrap_or_else(|e| e.into_inner()).is_empty()
    }''' % CREDIT + s[b + 1:]
    notes.append('host.rs: rec, rec7, must_run, skippable hinter untouched')
regex_once('host.rs', r'(?P<i>[ \t]*)if list\.released\(\) \{\n(?P<j>[ \t]*)crate::allocators::skipped\(\);\n(?P=i)\} else \{\n',
           lambda m: ('%sif list.released() {\n%scrate::allocators::skipped();\n%s} else if late && !own && list.skippable() {\n'
                      '%s// GL0KK 1.4.6 (%s): a list of the title\'s with nothing for\n'
                      '%s// the card is left out (`HostList::skippable`).\n%scrate::allocators::skipped_empty();\n%s} else {\n')
           % (m.group('i'), m.group('j'), m.group('i'), m.group('j'), CREDIT, m.group('j'), m.group('j'), m.group('i')),
           'Abgabe: leere Listen des Titels weglassen')
# the places that record into a host list
in_fn('host.rs', r'\bfn own_use\s*\(\s*&self', {'call': 1})
in_fn('host.rs', r'\bfn own_back\s*\(\s*&self\s*\)', {'call': 1})
in_fn('host.rs', r'\bfn twin_copy\s*\(\s*&self', {'ref': 1})
in_fn('host.rs', r'\bpub\(crate\) fn twin_out\s*\(\s*&self', {'ref': 3})
in_fn('host.rs', r'\bfn note\s*\(\s*&self,\s*what', {'call': 1})
in_fn('host.rs', r'\bpub\(crate\) fn close\s*\(\s*&self\s*\)', {'call': 2})
in_fn('host.rs', r'\bpub\(crate\) fn card_constants_at\s*\(', {'call': 4})
in_fn('host.rs', r'\bfn zero_card_budget\s*\(\s*&self', {'call': 2, 'cast': 1})
in_fn('host.rs', r'\bfn card_budget_out\s*\(\s*&self\s*\)', {'call': 3})
in_fn('draw.rs', r'\bpub\(crate\) fn dispatch\s*\(\s*&mut self,\s*list:\s*&HostList', {'call': 2})
in_fn('draw.rs', r'\bpub\(crate\) fn dispatch_mesh\s*\(\s*&mut self,\s*list:\s*&HostList', {'cast': 1})
in_fn('draw.rs', r'\bpub\(crate\) fn draw\s*\(\s*&mut self,\s*list:\s*&HostList', {'call': 1})
in_fn('draw.rs', r'\bpub\(crate\) fn draw_indexed\s*\(\s*&mut self,\s*list:\s*&HostList', {'call': 1})
in_fn('draw.rs', r'\bpub\(crate\) fn execute_indirect\s*\(\s*&mut self,\s*list:\s*&HostList', {'call': 2})
in_fn('draw.rs', r'\bfn cells_before\s*\(', {'ref': 1})
in_fn('draw.rs', r'\bfn cells_after\s*\(', {'ref': 1})
in_fn('list.rs', r'\bextern "system" fn barrier\s*\(', {'call': 1})
in_fn('list.rs', r'\bfn copy_owned\s*\(', {'call': 4})
in_fn('list.rs', r'\bextern "system" fn copy_resource\s*\(', {'call': 1})
in_fn('list.rs', r'\bextern "system" fn copy_texture_region\s*\(', {'call': 1})
in_fn('list.rs', r'\bfn owned_footprint_source\s*\(', {'call': 2})
in_fn('list.rs', r'\bfn read_back\s*\(\s*list:', {'call': 2})
in_fn('list.rs', r'\bpub\(crate\) fn copy_into_block\s*\(', {'call': 1})
in_fn('list.rs', r'\bextern "system" fn resolve\s*\(', {'call': 1, 'cast': 1})
in_fn('list.rs', r'\bextern "system" fn clear_rtv\s*\(', {'call': 1})
in_fn('list.rs', r'\bextern "system" fn clear_dsv\s*\(', {'call': 1})
in_fn('barriers.rs', r'\bpub\(crate\) fn wait\s*\(\s*list:\s*&HostList', {'list7': 1})
in_fn('barriers.rs', r'\bpub\(crate\) fn title_groups\s*\(', {'list7': 1})
in_fn('barriers.rs', r'\bpub\(crate\) fn sync_wait\s*\(', {'list7': 1})
in_fn('query.rs', r'\bfn end_segment\s*\(\s*&mut self', {'call': 1})
in_fn('query.rs', r'\bfn begin_segment\s*\(\s*&mut self', {'call': 1})
in_fn('query.rs', r'\bpub\(crate\) fn close\s*\(\s*list:', {'call': 1})
for fn in ('begin', 'end'):
    regex_once('query.rs', r'(pub\(crate\) fn %s\(list: &crate::host::HostList, heap: This, kind: u32, index: u32\) \{\n)' % fn,
               lambda m: m.group(1) + "    // GL0KK 1.4.6 (as ReVictory-RDNA3): its answers come from the list's run: the list runs.\n"
               '    list.must_run();\n', 'query::%s: Liste laeuft' % fn)
regex_once('query.rs', r'(pub\(crate\) fn take_over\(list: &crate::host::HostList, open: Vec<Open>\) \{\n    if open\.is_empty\(\) \{\n        return;\n    \}\n)',
           lambda m: m.group(1) + '    // GL0KK 1.4.6 (as ReVictory-RDNA3): the list runs.\n    list.must_run();\n', 'query::take_over: Liste laeuft')
in_fn('hudless.rs', r'\bpub\(crate\) fn before_target_draw\s*\(', {'call': 1, 'ref': 2})
in_fn('indirect.rs', r'\bpub\(crate\) fn record_check\s*\(', {'ref': 1})
in_fn('indirect.rs', r'\bfn clamp_into_at\s*\(', {'ref': 1})
in_fn('dlssfg.rs', r'\bpub\(crate\) fn dispatched\s*\(', {'call': 4})
in_fn('passrec.rs', r'\bfn texture\s*\(\s*list:\s*&HostList', {'ref': 1})
in_fn('passrec.rs', r'\bfn card_constants\s*\(\s*list:\s*&HostList', {'call': 1})
in_fn('capture.rs', r'\bpub\(crate\) fn draw_bytes\s*\(', {'call': 1})
in_fn('rt.rs', r'\bpub\(crate\) fn copied\s*\(', {'call': 1, 'cast': 1})
in_fn('rt.rs', r'\bfn record_jobs\s*\(', {'call': '+', 'cast': 1})
in_fn('rt.rs', r'\bfn give_sizes\s*\(', {'call': 3})
in_fn('rt.rs', r'\bfn write_copies\s*\(', {'call': 1})
in_fn('sharpen.rs', r'\bpub\(crate\) fn record\s*\(\s*list:\s*&HostList', {'ref': 1})
in_fn('texture.rs', r'\bpub\(crate\) fn alias\s*\(', {'call': 5})
for name in ('fsr.rs', 'dlss.rs'):
    s = load(name)
    pat, rep = RULES['raw']
    new, n = pat.subn(rep, s)
    if n != 1:
        fail('%s: Regel raw %d-mal, erwartet 1' % (name, n))
    files[name] = new
    notes.append('%s: raw %d (die Liste fuer die Laufzeit des Hochskalierers)' % (name, n))
# the counters and the frame line
once('allocators.rs', '''pub(crate) fn skipped() {
    COUNTS[SKIPPED].fetch_add(1, Relaxed);
}
''', '''pub(crate) fn skipped() {
    COUNTS[SKIPPED].fetch_add(1, Relaxed);
}

/// GL0KK 1.4.6 (%s): host lists a submission left out as they held nothing for
/// the card (`crate::host::HostList::skippable`), since the last report.
static SKIPPED_EMPTY: AtomicU64 = AtomicU64::new(0);

/// A submission left out a host list with nothing for the card.
pub(crate) fn skipped_empty() {
    SKIPPED_EMPTY.fetch_add(1, Relaxed);
}
''' % CREDIT, 'Zaehler skipped_empty')
once('allocators.rs', '''         {} alive, {free} of them reset and free; host lists not sent as they held nothing {:.1}{untouched}",''',
     '''         {} alive, {free} of them reset and free; host lists not sent as they held nothing {:.1}, as they held \\
         nothing for the card {empty:.1}{untouched}",''', 'Bildzeile: leere Listen')
s = load('allocators.rs')
m = list(re.finditer(r'\n(?P<i>[ \t]*)tracing::debug!\(\n[ \t]*"command allocators a frame:', s))
if len(m) != 1:
    fail('allocators.rs: tracing::debug! der Bildzeile %d-mal gefunden, erwartet 1' % len(m))
else:
    i = m[0].group('i')
    files['allocators.rs'] = s[:m[0].start()] + '''
%slet empty = SKIPPED_EMPTY.swap(0, Relaxed) as f64 / frames;
%sif empty > 0.0 {
%s    // Said at the first report with any, then at every 60th (the debug line has it every time).
%s    static REPORTS: AtomicU64 = AtomicU64::new(0);
%s    if REPORTS.fetch_add(1, Relaxed) %% 60 == 0 {
%s        tracing::info!("host lists left out a frame as they held nothing for the card (GL0KK_SKIP_EMPTY_LISTS): {empty:.1}");
%s    }
%s}''' % ((i,) * 8) + s[m[0].start():]
    notes.append('allocators.rs: Bildzeile und Info-Zeile')
s = load('cardzones.rs')
if re.search(r'\npub\(crate\) fn on\(\) -> bool \{', s):
    notes.append('cardzones.rs: on() schon pub(crate)')
else:
    regex_once('cardzones.rs', r'\n#\[inline\(always\)\]\nfn on\(\) -> bool \{', '\n#[inline(always)]\npub(crate) fn on() -> bool {',
               'cardzones::on oeffentlich in der Kiste')

# ---- 2. FSR: a pinned version refused -> the runtime's own pick ---------------------------------------------------
s = load('fsr.rs')
if 'std::env::var("GL0KK_FSR_VERSION")' in s:
    regex_once('fsr.rs', r'(?P<i>[ \t]*)let result = unsafe \{ \(api\.create\)\(&mut context, &mut create\.header, std::ptr::null\(\)\) \};\n',
               lambda m: ('%(i)slet mut result = unsafe { (api.create)(&mut context, &mut create.header, std::ptr::null()) };\n'
                          '%(i)s// GL0KK 1.4.6: a version GL0KK_FSR_VERSION pinned (GL0KK: 3.1 on Radeon cards before the RX 9000)\n'
                          '%(i)s// that the runtime refuses does not leave the title without its upscaling: the runtime\'s own\n'
                          '%(i)s// pick is asked for once more, the chain without the pin.\n'
                          '%(i)sif (result != ffx::OK || context.is_null()) && override_desc.is_some() {\n'
                          '%(i)s    tracing::warn!(result, "FSR: the upscaler version GL0KK_FSR_VERSION pinned was refused; the runtime\'s own pick is asked for");\n'
                          '%(i)s    version_desc.header.next = std::ptr::null_mut();\n'
                          '%(i)s    backend.header.next = if version.is_some() { std::ptr::from_mut(&mut version_desc.header) } else { std::ptr::null_mut() };\n'
                          '%(i)s    create.header.next = std::ptr::from_mut(&mut backend.header);\n'
                          '%(i)s    context = std::ptr::null_mut();\n'
                          '%(i)s    // SAFETY: as above, the chain without the pin.\n'
                          '%(i)s    result = unsafe { (api.create)(&mut context, &mut create.header, std::ptr::null()) };\n'
                          '%(i)s}\n') % {'i': m.group('i')}, 'FSR: Rueckfall ohne festgelegte Version')
else:
    notes.append('fsr.rs: kein GL0KK_FSR_VERSION in dieser Engine (NVIDIA): kein Rueckfall noetig')

# ---- check what is left -------------------------------------------------------------------------------------------
left = []
for name, s in sorted(files.items()):
    for rule in ('call', 'list7', 'cast', 'raw'):
        for m in RULES[rule][0].finditer(s):
            line = s.count('\n', 0, m.start()) + 1
            left.append('%s:%d %s' % (name, line, ' '.join(s[m.start():m.start() + 60].split())))
if errors:
    print('perf_fix: FEHLER, nichts geschrieben:')
    for e in errors:
        print('  ' + e)
    sys.exit(1)
for n in notes:
    print('perf_fix: ' + n)
print('perf_fix: in den geaenderten Dateien noch ohne rec (Listen der Schicht selbst?): %d' % len(left))
for l in left:
    print('  ' + l)
if CHECK:
    print('perf_fix: nur geprueft (--check), nichts geschrieben')
    sys.exit(0)
for name, s in files.items():
    with open(os.path.join(GPU, name), 'w', encoding='utf-8', newline='') as f:
        f.write(s.replace('\n', nls[name]))
print('perf_fix: %d Dateien geschrieben' % len(files))
