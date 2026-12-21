// ─────────────────────────────────────────────────────────────────────────────
//  player.js  -  the page around a web build.
//
//  1. checks what the browser can do, and says so in plain words if it is not
//     enough;
//  2. downloads game.json's files and the .NET runtime (only the assemblies the
//     game's scripts reach), with one progress bar;
//  3. puts the files where the engine looks for them (/game, in memory) and
//     opens the folder that lasts between visits (/save/..., IndexedDB);
//  4. starts C#, then the engine, and calls it once per display frame;
//  5. collects keyboard, mouse, touch and gamepad for WebPlatform.cpp, which
//     reads them through ElintriaPage (below) from inside the frame.
//
//  A plain script, not a module: a module does not even load from file://, and
//  then nobody could say why.
// ─────────────────────────────────────────────────────────────────────────────
(function () {
    'use strict';

    const $ = id => document.getElementById(id);
    const stage = $('stage'), canvas = $('canvas');
    const query = new URLSearchParams(location.search);

    // What the build wrote into the page; a placeholder it does not know stays
    // as it is and counts as not given.
    const setting = (name, otherwise) => {
        const v = document.body.dataset[name];
        return v === undefined || v === '' || v.startsWith('{{') ? otherwise : v;
    };
    const game = {
        product: setting('product', 'Game'),
        company: setting('company', ''),
        width: +setting('width', 1280) || 1280,
        height: +setting('height', 720) || 720,
        background: setting('background', '#101014'),
        icon: setting('icon', ''),
        fit: setting('fit', 'window')
    };

    // ── Looks ────────────────────────────────────────────────────────────────
    const root = document.documentElement.style;
    root.setProperty('--bg', game.background);
    {
        // Light backgrounds get dark text. The browser turns any CSS colour into rgb().
        const c = getComputedStyle(stage).backgroundColor.match(/[\d.]+/g) || [0, 0, 0];
        if (0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2] > 150) {
            root.setProperty('--ink', '#17171c'); root.setProperty('--dim', '#55555f'); root.setProperty('--accent', '#2f62e0');
        }
    }
    document.title = game.product;
    $('name').textContent = game.product;
    if (game.icon) {
        $('favicon').href = game.icon;
        $('logo').onload = () => { $('logo').hidden = false; };
        $('logo').src = game.icon;
    }

    const status = text => { $('status').textContent = text; };
    const progress = part => {
        const p = Math.max(0, Math.min(100, part * 100));
        $('fill').style.width = p + '%';
        $('bar').setAttribute('aria-valuenow', Math.round(p));
    };

    // ── Messages ─────────────────────────────────────────────────────────────
    const log = [];             // the program's last lines, for the error panel
    const keep = line => { log.push(String(line)); if (log.length > 200) log.shift(); };
    for (const n of ['log', 'warn', 'error']) {
        const write = console[n].bind(console);
        console[n] = (...a) => { keep(a.join(' ')); write(...a); };
    }

    const boxes = [];
    function showNext() {
        const b = boxes[0];
        $('panel').hidden = !b;
        if (!b) { canvas.focus({ preventScroll: true }); return; }
        $('panel').className = b.error ? 'error' : '';
        $('panelTitle').textContent = b.title;
        $('panelText').textContent = b.text;
        $('panelMore').hidden = !b.details;
        $('panelLog').textContent = b.details || '';
        $('panelButtons').replaceChildren(...b.buttons.map(([label, action]) => {
            const e = document.createElement('button');
            e.type = 'button';
            e.textContent = label;
            e.onclick = () => { if (action && action(e) === false) return; boxes.shift(); showNext(); };
            return e;
        }));
        const last = $('panelButtons').lastElementChild;
        if (last) last.focus({ preventScroll: true });
    }
    function box(title, text, options) {
        boxes.push(Object.assign({ title, text, error: false, details: '', buttons: [['OK', null]] }, options));
        if (document.pointerLockElement) document.exitPointerLock();
        if (boxes.length === 1) showNext();
    }

    let failed = false;
    function fail(title, text, details) {
        if (failed) return;
        failed = true;
        running = false;
        console.error(title + ': ' + text + (details ? '\n' + details : ''));
        $('loading').classList.add('done');
        boxes.length = 0;
        box(title, text, {
            error: true, details,
            buttons: [
                ...(details ? [['Copy details', b => {
                    page.setClipboard(title + '\n' + text + '\n\n' + details);
                    b.textContent = 'Copied';
                    return false;
                }]] : []),
                ['Reload', () => { location.reload(); return false; }]
            ]
        });
    }

    let toastTimer = 0;
    function toast(content, seconds) {
        const t = $('toast');
        t.replaceChildren(content);
        t.hidden = false;
        clearTimeout(toastTimer);
        toastTimer = setTimeout(() => { t.hidden = true; }, (seconds || 4) * 1000);
    }

    // What to tell the player about something thrown out of the program.
    function describe(e) {
        const M = page.module;
        if (e && typeof WebAssembly.Exception === 'function' && e instanceof WebAssembly.Exception) {
            try { if (M && M.getExceptionMessage) return 'C++ ' + M.getExceptionMessage(e).filter(Boolean).join(': '); } catch (x) { }
            return 'a C++ error nothing caught';
        }
        const m = String(e && e.message || e);
        if (/out of memory|OOM|memory allocation|Array buffer allocation/i.test(m)) return 'the browser ran out of memory (' + m + ')';
        return m;
    }
    const details = e => (e && e.stack ? e.stack + '\n\n' : '') + log.slice(-60).join('\n');

    // ── What the browser must have ───────────────────────────────────────────
    function missing() {
        if (location.protocol === 'file:')
            return 'A browser does not let a page opened straight from the disk load its files. Put the folder on a web server ' +
                   '(or use Build And Run in the editor, which starts a small one) and open its http:// address.';
        const old = 'Update the browser, or use a current Chrome, Edge, Firefox or Safari.';
        if (typeof WebAssembly !== 'object' || !WebAssembly.validate) return 'This browser has no WebAssembly. ' + old;
        const ok = (...code) => WebAssembly.validate(new Uint8Array([0, 97, 115, 109, 1, 0, 0, 0, ...code]));
        // A function returning i8x16.splat(0); a function with try ... catch_all ... end.
        if (!ok(1, 5, 1, 96, 0, 1, 123, 3, 2, 1, 0, 10, 8, 1, 6, 0, 65, 0, 253, 15, 11)) return 'This browser\'s WebAssembly has no SIMD instructions. ' + old;
        if (!ok(1, 4, 1, 96, 0, 0, 3, 2, 1, 0, 10, 8, 1, 6, 0, 6, 64, 25, 11, 11)) return 'This browser\'s WebAssembly has no exception handling. ' + old;
        if (typeof DecompressionStream !== 'function') return 'This browser cannot unpack compressed files. ' + old;
        const gl = document.createElement('canvas').getContext('webgl2');
        if (!gl) return 'WebGL 2 is not available. ' + (window.WebGL2RenderingContext
            ? 'The browser has it, but could not start it: turn on hardware acceleration in its settings, or update the graphics driver.' : old);
        const lose = gl.getExtension('WEBGL_lose_context');
        if (lose) lose.loseContext();
        return '';
    }

    // ── Downloads ────────────────────────────────────────────────────────────
    let total = 0, loaded = 0, shownAt = 0;
    const MB = n => (n / 1048576).toFixed(total < 10485760 ? 1 : 0);
    function count(bytes) {
        loaded += bytes;
        const now = performance.now();
        if (now - shownAt < 60 && loaded < total) return;
        shownAt = now;
        progress(total ? loaded / total * 0.95 : 0);
        status('Downloading ' + MB(Math.min(loaded, total)) + ' of ' + MB(total) + ' MB');
    }

    async function get(url, options) {
        let r, why = '';
        // A dropped connection is tried again; an answer of the server is not.
        for (let attempt = 0; attempt < 3; attempt++) {
            try { r = await fetch(url, options); break; }
            catch (e) { why = e.message; await new Promise(f => setTimeout(f, 500 * (attempt + 1))); }
        }
        if (!r) throw new Error('could not download ' + url + ': ' + why);
        if (!r.ok) throw new Error('could not download ' + url + ': the server answered ' + r.status + ' ' + r.statusText);
        return r;
    }

    // The response with its bytes counted as they come. |size| is what was
    // expected, so the sum ends right even when the host compresses.
    function counted(r, size, type) {
        let seen = 0;
        const reader = r.body ? r.body.getReader() : null;
        if (!reader) { count(size); return r; }
        const body = new ReadableStream({
            async pull(c) {
                const { done, value } = await reader.read();
                if (done) { count(size - seen); c.close(); return; }
                const n = Math.min(value.length, size - seen);
                seen += n;
                count(n);
                c.enqueue(value);
            },
            cancel(why) { return reader.cancel(why); }
        });
        return new Response(body, { status: 200, headers: { 'Content-Type': type } });
    }
    // The framework's files are stored as .gz and unpacked here, so they are small
    // on hosts that compress nothing. A host may send them already unpacked.
    async function unzipped(r, type) {
        const reader = r.body.getReader();
        let { done, value: first } = await reader.read();
        const body = new ReadableStream({
            async pull(c) {
                if (first) { c.enqueue(first); first = null; return; }
                if (!done) { let value; ({ done, value } = await reader.read()); if (!done) { c.enqueue(value); return; } }
                c.close();
            },
            cancel(why) { return reader.cancel(why); }
        });
        const zipped = first && first[0] === 0x1F && first[1] === 0x8B;
        return new Response(zipped ? body.pipeThrough(new DecompressionStream('gzip')) : body, { status: 200, headers: { 'Content-Type': type } });
    }
    const frameworkFile = (uri, size, type) => get(uri + '.gz').then(r => unzipped(counted(r, size, type), type));

    const bytesOf = async f => {
        const b = new Uint8Array(await counted(await get(f.path), f.size, 'application/octet-stream').arrayBuffer());
        if (b.length !== f.size) throw new Error(f.path + ' is not whole (' + b.length + ' of ' + f.size + ' bytes): upload the game again');
        return b;
    };

    // ── What WebPlatform.cpp reads ───────────────────────────────────────────
    const EV = { key: 1, char: 2, move: 3, delta: 4, button: 5, wheel: 6, resize: 7, focus: 8, close: 9 };
    const events = [];
    const gestures = new Set();     // 'lock', 'fullscreen': things only a click or key press may do
    const held = new Set();
    let running = false, relative = false, cursorShown = true, cursorKind = 'default';
    let clipboard = '', lockRefused = false, releasing = false;
    let refresh = 60, lastMessage = '';

    const push = (type, a, b, c, d) => {
        if (!running) return;
        const last = events[events.length - 1];
        // Only the pointer's last place in a frame matters, and only a delta's sum.
        if (last && last[0] === type) {
            if (type === EV.move) { last[1] = a; last[2] = b; return; }
            if (type === EV.delta || type === EV.wheel) { last[1] += a; last[2] += b; return; }
        }
        if (events.length < 4096) events.push([type, a || 0, b || 0, c || 0, d || 0]);
    };

    const active = () => !navigator.userActivation || navigator.userActivation.isActive;
    const gamepads = () => navigator.getGamepads ? [...navigator.getGamepads()].filter(p => p && p.connected) : [];

    const page = window.ElintriaPage = {
        game, module: null, saveDir: '/save', gameDir: '/game',

        // The canvas gets its new size here, inside the frame that draws it:
        // setting it clears the picture.
        nextEvent() {
            if (applySize()) return [EV.resize, canvas.width, canvas.height, 0, 0];
            return events.shift() || null;
        },
        size: () => [canvas.width, canvas.height],
        setTitle: t => { document.title = t; },
        setSize(w, h) { game.width = w; game.height = h; layout(); },

        setRelative(on) {
            if (on === relative) return;
            relative = on;
            if (on) tryLock();
            else {
                gestures.delete('lock');
                if (document.pointerLockElement === canvas) { releasing = true; document.exitPointerLock(); }
            }
            applyCursor();
        },
        showCursor(on) { cursorShown = on; applyCursor(); },
        setCursor(css) { if (css !== cursorKind) { cursorKind = css; applyCursor(); } },

        fullscreen: () => !!document.fullscreenElement,
        setFullscreen(on) {
            if (on === !!document.fullscreenElement) { gestures.delete('fullscreen'); return; }
            if (!on) { document.exitFullscreen().catch(() => { }); return; }
            if (active()) enterFullscreen(); else gestures.add('fullscreen');
        },
        display: () => [Math.round(screen.width * devicePixelRatio), Math.round(screen.height * devicePixelRatio)],
        refreshRate: () => refresh,
        focused: () => document.hasFocus() && !document.hidden,

        getClipboard: () => clipboard,
        setClipboard(text) {
            clipboard = text;
            const old = () => {     // where the clipboard interface is not allowed (some iframes)
                const t = document.createElement('textarea'), back = document.activeElement;
                t.value = text;
                t.style.cssText = 'position:fixed;opacity:0';
                document.body.append(t);
                t.select();
                try { document.execCommand('copy'); } catch (e) { }
                t.remove();
                if (back) back.focus({ preventScroll: true });
            };
            if (navigator.clipboard && navigator.clipboard.writeText) navigator.clipboard.writeText(text).catch(old); else old();
        },

        gamepad(index) {
            const p = gamepads()[index];
            if (!p) return null;
            const b = i => p.buttons[i] ? p.buttons[i].value : 0;
            // "standard" layout -> XINPUT_GAMEPAD_* bits
            const bits = [0x1000, 0x2000, 0x4000, 0x8000, 0x0100, 0x0200, 0, 0, 0x0020, 0x0010, 0x0040, 0x0080, 0x0001, 0x0002, 0x0004, 0x0008];
            let mask = 0;
            bits.forEach((bit, i) => { if (p.buttons[i] && p.buttons[i].pressed) mask |= bit; });
            const a = i => p.axes[i] || 0;
            return [mask, b(6), b(7), a(0), -a(1), a(2), -a(3)];
        },
        rumble(index, low, high) {
            const p = gamepads()[index], m = p && p.vibrationActuator;
            if (!m || !m.playEffect) return;
            if (low <= 0 && high <= 0) { if (m.reset) m.reset(); return; }
            m.playEffect('dual-rumble', { duration: 5000, strongMagnitude: Math.min(1, low), weakMagnitude: Math.min(1, high) }).catch(() => { });
        },

        openUrl(url) {
            let u;
            try { u = new URL(url, location.href); } catch (e) { return; }
            if (!/^(https?|mailto):$/.test(u.protocol)) return;
            // Without a click in the last seconds a browser blocks new windows: offer a link then.
            if (active()) { window.open(u.href, '_blank', 'noopener'); return; }
            const a = document.createElement('a');
            a.href = u.href; a.target = '_blank'; a.rel = 'noopener';
            a.textContent = 'Open ' + (u.host || u.pathname);
            toast(a, 10);
        },
        message(title, text, error) {
            console[error ? 'error' : 'log'](title + ': ' + text);
            lastMessage = text;
            box(title, text, { error });
        },
        sync: () => save(),
        // The engine's own loading, a step a frame after the downloads.
        loading(done, what) {
            progress(0.95 + done * 0.05);
            if (what) status(what);
        }
    };

    // ── Pointer lock and full screen: allowed after a click or a key only ────
    function tryLock() {
        if (document.pointerLockElement === canvas) return;
        if (!canvas.requestPointerLock) { lockRefused = true; return; }
        if (!active()) { gestures.add('lock'); return; }
        const refused = e => {
            // Within a second of Esc the browser says no, and the next click asks
            // again; in some iframes it always does, and the free pointer has to do.
            if (e && (e.name === 'NotSupportedError' || /sandbox/i.test(e.message))) lockRefused = true;
            if (relative) gestures.add('lock');
        };
        try {
            const p = canvas.requestPointerLock();
            if (p && p.catch) p.catch(refused);
        } catch (e) { refused(e); }
    }
    document.addEventListener('pointerlockerror', () => { if (relative) gestures.add('lock'); });
    document.addEventListener('pointerlockchange', () => {
        if (document.pointerLockElement === canvas) {
            lockRefused = false;
            if (!relative) { releasing = true; document.exitPointerLock(); }
            return;
        }
        // Esc gives the pointer back and the page never sees the key: the game
        // gets it here, so that its pause menu opens as on the desktop.
        if (relative && !releasing) {
            gestures.add('lock');
            if (page.focused() && !boxes.length) { push(EV.key, 0x1B, 1, 0); push(EV.key, 0x1B, 0, 0); }
        }
        releasing = false;
    });

    function enterFullscreen() {
        if (!stage.requestFullscreen) return;
        stage.requestFullscreen({ navigationUI: 'hide' }).then(() => {
            // Esc then goes to the game (held, it still leaves full screen).
            if (navigator.keyboard && navigator.keyboard.lock) navigator.keyboard.lock(['Escape']).catch(() => { });
        }).catch(() => { });
    }

    const contexts = page.audio = [];       // the game's sound (one AudioContext, made by OpenAL)
    for (const name of ['AudioContext', 'webkitAudioContext']) {
        const Base = window[name];
        if (Base) window[name] = class extends Base { constructor(...a) { super(...a); contexts.push(this); } };
    }
    const sound = on => contexts.forEach(c => {
        if (c.state === 'closed' || on === (c.state === 'running')) return;
        (on ? c.resume() : c.suspend()).catch(() => { });
    });

    function gesture() {
        if (!document.hidden) sound(true);
        if (gestures.delete('lock') && relative) tryLock();
        if (gestures.delete('fullscreen')) enterFullscreen();
    }

    function applyCursor() { canvas.style.cursor = relative || !cursorShown ? 'none' : cursorKind; }

    // ── Size ─────────────────────────────────────────────────────────────────
    let wanted = [1, 1];
    const touchScreen = matchMedia('(pointer: coarse)').matches;
    function layout() {
        if (game.fit === 'aspect') {
            const k = Math.min(stage.clientWidth / game.width, stage.clientHeight / game.height);
            canvas.style.width = Math.floor(game.width * k) + 'px';
            canvas.style.height = Math.floor(game.height * k) + 'px';
        } else { canvas.style.width = canvas.style.height = ''; }
        const w = canvas.clientWidth, h = canvas.clientHeight;
        let ratio = Math.min(devicePixelRatio || 1, 2);
        // A phone has more pixels than its graphics can fill 60 times a second.
        if (touchScreen) ratio = Math.min(ratio, Math.sqrt(2100000 / Math.max(1, w * h)));
        wanted = [Math.max(1, Math.round(w * ratio)), Math.max(1, Math.round(h * ratio))];
    }
    function applySize() {
        if (canvas.width === wanted[0] && canvas.height === wanted[1]) return false;
        canvas.width = wanted[0];
        canvas.height = wanted[1];
        return true;
    }
    new ResizeObserver(layout).observe(stage);
    window.addEventListener('resize', layout);

    // ── Keyboard ─────────────────────────────────────────────────────────────
    // keyCode is the Windows virtual key code of the player's own layout, which
    // is what the engine's KeyCode is; Firefox differs for a few keys.
    const CODES = {
        ShiftLeft: 0xA0, ShiftRight: 0xA1, ControlLeft: 0xA2, ControlRight: 0xA3, AltLeft: 0xA4, AltRight: 0xA5, MetaLeft: 0x5B, MetaRight: 0x5C,
        OSLeft: 0x5B, OSRight: 0x5C, NumpadEnter: 0x0D, Backspace: 8, Tab: 9, Enter: 13, Escape: 27, Space: 32, CapsLock: 20,
        ArrowLeft: 37, ArrowUp: 38, ArrowRight: 39, ArrowDown: 40, Insert: 45, Delete: 46, Home: 36, End: 35, PageUp: 33, PageDown: 34,
        Semicolon: 0xBA, Equal: 0xBB, Comma: 0xBC, Minus: 0xBD, Period: 0xBE, Slash: 0xBF, Backquote: 0xC0,
        BracketLeft: 0xDB, Backslash: 0xDC, BracketRight: 0xDD, Quote: 0xDE, IntlBackslash: 0xE2
    };
    const SIDED = /^(Shift|Control|Alt|Meta|OS)(Left|Right)$/;
    const FIREFOX = { 59: 0xBA, 61: 0xBB, 173: 0xBD, 163: 0xBF, 60: 0xE2, 224: 0x5B };
    const gecko = /Gecko\/\d/.test(navigator.userAgent);
    function virtualKey(e) {
        if (SIDED.test(e.code)) return CODES[e.code];
        let k = e.keyCode;
        if (gecko && FIREFOX[k]) k = FIREFOX[k];
        if (k && k !== 229 && k < 255) return k;        // 229: an input method has the key
        if (CODES[e.code]) return CODES[e.code];
        let m;
        if ((m = /^Key([A-Z])$/.exec(e.code))) return m[1].charCodeAt(0);
        if ((m = /^Digit(\d)$/.exec(e.code))) return 48 + +m[1];
        if ((m = /^Numpad(\d)$/.exec(e.code))) return 96 + +m[1];
        if ((m = /^F(\d+)$/.exec(e.code))) return 111 + +m[1];
        return 0;
    }
    // What stays the browser's: reload, full screen, developer tools, zoom.
    function browserKey(e) {
        if (/^F(5|11|12)$/.test(e.key) || e.metaKey) return true;
        if (!e.ctrlKey || e.altKey) return false;
        return e.shiftKey ? /^[ijcrt]$/i.test(e.key) : /^[+\-=0vcx]$/i.test(e.key);     // v c x: the copy and paste events follow
    }
    const releaseKeys = () => { held.forEach(k => push(EV.key, k, 0, 0)); held.clear(); };
    window.addEventListener('keydown', e => {
        if (!running || boxes.length) return;
        const vk = virtualKey(e);
        if (!browserKey(e)) e.preventDefault();
        gesture();
        if (vk) { push(EV.key, vk, 1, e.repeat ? 1 : 0); held.add(vk); }
        // AltGr arrives as Ctrl+Alt with the character it makes.
        if ([...e.key].length === 1 && !e.metaKey && e.ctrlKey === e.altKey) push(EV.char, e.key.codePointAt(0));
    });
    window.addEventListener('keyup', e => {
        if (!running) return;
        const vk = virtualKey(e);
        if (vk) { push(EV.key, vk, 0, 0); held.delete(vk); }
        if (e.key === 'Alt') e.preventDefault();        // or Windows browsers open their menu
        if (e.key === 'Meta') releaseKeys();            // macOS never reports the release of a key held with Cmd
    });
    document.addEventListener('paste', e => { if (e.clipboardData) clipboard = e.clipboardData.getData('text/plain'); });

    // ── Mouse ────────────────────────────────────────────────────────────────
    const place = e => {
        const r = canvas.getBoundingClientRect();
        return [Math.round((e.clientX - r.left) * canvas.width / Math.max(1, r.width)), Math.round((e.clientY - r.top) * canvas.height / Math.max(1, r.height))];
    };
    const BUTTON = [0, 2, 1, 3, 4];     // DOM: left middle right back forward
    const pressed = new Set();
    let touchedAt = -1e9;               // a touch is followed by made-up mouse events
    const madeUp = () => performance.now() - touchedAt < 800;

    canvas.addEventListener('mousedown', e => {
        if (madeUp()) return;
        e.preventDefault();
        canvas.focus({ preventScroll: true });
        gesture();
        pressed.add(e.button);
        push(EV.button, BUTTON[e.button] || 0, 1, ...place(e));
    });
    window.addEventListener('mouseup', e => {
        if (!pressed.delete(e.button)) return;
        e.preventDefault();
        push(EV.button, BUTTON[e.button] || 0, 0, ...place(e));
    });
    let restX = 0, restY = 0;
    window.addEventListener('mousemove', e => {
        if (!running || madeUp()) return;
        if (relative) {
            // Until the first click the browser has not given the pointer away;
            // where it never will, the free pointer's movement has to do.
            if (document.pointerLockElement !== canvas && !lockRefused) return;
            restX += e.movementX; restY += e.movementY;
            const dx = Math.trunc(restX), dy = Math.trunc(restY);
            restX -= dx; restY -= dy;
            if (dx || dy) push(EV.delta, dx, dy);
            return;
        }
        if (e.target !== canvas && !pressed.size) return;
        push(EV.move, ...place(e));
    });
    canvas.addEventListener('wheel', e => {
        e.preventDefault();
        // wheelDelta counts 120 a notch whatever the page's zoom is.
        const unit = e.deltaMode === 1 ? 3 : e.deltaMode === 2 ? 1 : 100;
        const dy = e.wheelDeltaY !== undefined ? e.wheelDeltaY / 120 : -e.deltaY / unit;
        const dx = e.wheelDeltaX !== undefined ? -e.wheelDeltaX / 120 : e.deltaX / unit;
        push(EV.wheel, dx, dy);
    }, { passive: false });
    for (const n of ['contextmenu', 'auxclick', 'dragstart', 'selectstart', 'gesturestart'])
        canvas.addEventListener(n, e => e.preventDefault());

    // ── Touch: one finger is the left button, two scroll ─────────────────────
    // While the game holds the pointer (a first person view) a finger turns the
    // view and a short tap is the click.
    const fingers = new Map();
    let finger = -1, scrollY = null;
    canvas.addEventListener('pointerdown', e => {
        if (e.pointerType === 'mouse') return;
        e.preventDefault();
        touchedAt = performance.now();
        const [x, y] = place(e);
        fingers.set(e.pointerId, { x, y, x0: x, y0: y, at: touchedAt });
        try { canvas.setPointerCapture(e.pointerId); } catch (x) { }
        canvas.focus({ preventScroll: true });
        if (finger >= 0) {
            const f = fingers.get(finger);
            if (f && fingers.size === 2 && !relative) { push(EV.button, 0, 0, f.x, f.y); scrollY = y; }
            return;
        }
        finger = e.pointerId;
        if (relative) return;
        push(EV.move, x, y);
        push(EV.button, 0, 1, x, y);
    });
    canvas.addEventListener('pointermove', e => {
        const f = fingers.get(e.pointerId);
        if (!f) return;
        const [x, y] = place(e);
        const dx = x - f.x, dy = y - f.y;
        f.x = x; f.y = y;
        if (relative) { if (dx || dy) push(EV.delta, dx, dy); return; }
        if (scrollY !== null) {
            if (Math.abs(y - scrollY) >= canvas.height / 20) { push(EV.wheel, 0, Math.sign(y - scrollY)); scrollY = y; }
            return;
        }
        if (e.pointerId === finger) push(EV.move, x, y);
    });
    const lift = e => {
        const f = fingers.get(e.pointerId);
        if (!f) return;
        touchedAt = performance.now();
        fingers.delete(e.pointerId);
        gesture();
        if (relative) {
            if (touchedAt - f.at < 250 && Math.hypot(f.x - f.x0, f.y - f.y0) < 20) {
                push(EV.button, 0, 1, f.x, f.y);
                setTimeout(() => push(EV.button, 0, 0, f.x, f.y), 60);
            }
        } else if (e.pointerId === finger && scrollY === null) push(EV.button, 0, 0, f.x, f.y);
        if (e.pointerId === finger) finger = -1;
        if (!fingers.size) { scrollY = null; finger = -1; }
    };
    canvas.addEventListener('pointerup', lift);
    canvas.addEventListener('pointercancel', lift);
    for (const n of ['touchstart', 'touchmove', 'touchend']) canvas.addEventListener(n, e => e.preventDefault(), { passive: false });

    // ── Focus ────────────────────────────────────────────────────────────────
    let focused = true;
    function focusChanged() {
        const now = page.focused();
        if (now === focused) return;
        focused = now;
        if (!now) {             // no key-up reaches a page without the focus
            releaseKeys();
            pressed.forEach(b => push(EV.button, BUTTON[b] || 0, 0, 0, 0));
            pressed.clear();
        }
        push(EV.focus, now ? 1 : 0);
    }
    window.addEventListener('focus', focusChanged);
    window.addEventListener('blur', () => setTimeout(focusChanged));
    document.addEventListener('visibilitychange', () => {
        sound(!document.hidden);
        focusChanged();
        if (document.hidden) save();
    });

    // ── Full screen button ───────────────────────────────────────────────────
    const fsButton = $('fullscreen');
    let fsTimer = 0;
    function showFullscreenButton() {
        if (!running || document.pointerLockElement || document.fullscreenElement) return;
        fsButton.classList.add('shown');
        clearTimeout(fsTimer);
        fsTimer = setTimeout(() => fsButton.classList.remove('shown'), 2500);
    }
    if (document.fullscreenEnabled) {
        fsButton.hidden = false;
        fsButton.onclick = () => { enterFullscreen(); fsButton.classList.remove('shown'); canvas.focus({ preventScroll: true }); };
        window.addEventListener('pointermove', showFullscreenButton);
        window.addEventListener('pointerdown', showFullscreenButton);
    }

    // ── Saved files ──────────────────────────────────────────────────────────
    // page.saveDir lasts (IndexedDB), and is the home folder too, so what a script
    // writes under LocalApplicationData lasts. What it writes beside the game
    // (/game, the current folder) is copied there and put back at the next start.
    // Hosts put many games under one address (and change the path with each
    // upload), so the folder is named after the game.
    const clean = s => s.replace(/[^\w.\- ]+/g, '_').trim();
    page.saveDir = '/save/' + (game.company ? clean(game.company) + '.' : '') + (clean(game.product) || 'Game');
    const beside = page.saveDir + '/.game', shipped = new Set(), copied = new Map();
    let saving = false, again = false, lasting = false;

    function walk(dir, f) {
        const FS = page.module.FS;
        for (const n of FS.readdir(dir)) {
            if (n === '.' || n === '..') continue;
            const p = dir + '/' + n, s = FS.stat(p);
            if (FS.isDir(s.mode)) walk(p, f); else f(p, +s.mtime);
        }
    }
    function copy(from, to) {
        const FS = page.module.FS;
        FS.mkdirTree(to.slice(0, to.lastIndexOf('/')));
        FS.writeFile(to, FS.readFile(from));
    }
    function keepWritten() {
        const there = new Set();
        walk(page.gameDir, (p, time) => {
            if (shipped.has(p) || p.startsWith(page.gameDir + '/Shaders/')) return;      // the engine writes its shaders out at every start
            there.add(p);
            if (copied.get(p) === time) return;
            copy(p, beside + p.slice(page.gameDir.length));
            copied.set(p, time);
        });
        for (const p of [...copied.keys()]) if (!there.has(p)) {
            copied.delete(p);
            page.module.FS.unlink(beside + p.slice(page.gameDir.length));
        }
    }
    function putBack() {
        if (!page.module.FS.analyzePath(beside).exists) return;
        walk(beside, p => { const to = page.gameDir + p.slice(beside.length); if (!shipped.has(to)) copy(p, to); });
        walk(page.gameDir, (p, time) => { if (!shipped.has(p)) copied.set(p, time); });
    }

    function save() {
        const M = page.module;
        if (!M || !lasting) return;
        if (saving) { again = true; return; }
        saving = true;
        try { keepWritten(); } catch (e) { console.warn('saving failed: ' + (e.message || e)); }
        M.FS.syncfs(false, e => {
            saving = false;
            if (e) { console.warn('saving failed: ' + (e.message || e)); seen = ''; }
            if (again) { again = false; save(); }
        });
    }
    // Looked at often, so that little is lost when the page is closed: what is
    // begun while it closes (pagehide) may not be finished any more.
    let seen = '';
    function saveWritten() {
        let files = 0, times = 0;
        const add = (p, time) => { ++files; times += time; };
        try { walk(page.saveDir, add); walk(page.gameDir, add); } catch (e) { return; }
        const now = files + '/' + times;
        if (now === seen) return;
        seen = now;
        save();
    }
    window.addEventListener('pagehide', save);
    document.addEventListener('visibilitychange', () => { if (document.hidden) save(); });

    // ── Start ────────────────────────────────────────────────────────────────
    const assemblyName = file => file.replace(/^.*\//, '').replace(/\.(wasm|dll)$/, '');

    async function load() {
        const manifest = await (await get('game.json', { cache: 'no-cache' })).json();
        const framework = await (await get('_framework/framework.json', { cache: 'no-cache' })).json();
        const files = manifest.files || [];

        // The scripts first: what they refer to decides what else is needed.
        const data = new Map();
        const scripts = files.filter(f => /\.dll$/i.test(f.path)), rest = files.filter(f => !/\.dll$/i.test(f.path));
        total = files.reduce((n, f) => n + f.size, 0) + framework.wasm;
        for (const f of scripts) data.set(f.path, await bytesOf(f));
        const roots = new Set(framework.roots);
        data.forEach(b => ElintriaAssemblies.assemblyRefs(b).forEach(r => roots.add(r)));
        const need = ElintriaAssemblies.closure(framework.assemblies, roots);
        need.forEach(n => { total += framework.assemblies[n].size; });

        const { dotnet } = await import(new URL('_framework/dotnet.js', document.baseURI).href);
        const runtime = dotnet
            .withModuleConfig({
                onConfigLoaded: c => {
                    for (const k of ['coreAssembly', 'assembly'])
                        if (c.resources[k]) c.resources[k] = c.resources[k].filter(r => need.has(assemblyName(r.virtualPath || r.name)));
                },
                print: l => console.log(l),
                printErr: l => console.error(l),
                onAbort: why => { keep('abort: ' + why); }
            })
            .withEnvironmentVariable('HOME', page.saveDir)
            .withEnvironmentVariable('XDG_DATA_HOME', page.saveDir)
            .withEnvironmentVariable('XDG_CONFIG_HOME', page.saveDir)
            .withResourceLoader((type, name, uri) => {
                // Any host's content type will do: the right one is set here.
                if (type === 'dotnetwasm') return frameworkFile(uri, framework.wasm, 'application/wasm');
                if (type === 'assembly') {
                    const a = framework.assemblies[assemblyName(name)];
                    return frameworkFile(uri, a ? a.size : 0, 'application/octet-stream');
                }
                return undefined;       // the scripts, as they are
            })
            .create();
        runtime.catch(() => { });       // reported below, after the game's own files

        const queue = rest.slice();
        const worker = async () => { for (let f; (f = queue.shift());) data.set(f.path, await bytesOf(f)); };
        await Promise.all([worker(), worker(), worker(), worker()]);
        const rt = await runtime;
        if (loaded < total) count(total - loaded);
        return { rt, data };
    }

    // game/Scenes/A.elscene -> /game/Scenes/A.elscene
    function unpack(FS, data) {
        FS.mkdirTree(page.gameDir);
        data.forEach((bytes, path) => {
            const to = '/' + path.replace(/^\.?\//, '');
            FS.mkdirTree(to.slice(0, to.lastIndexOf('/')) || '/');
            FS.writeFile(to, bytes, { canOwn: true });
            shipped.add(to);
        });
        FS.chdir(page.gameDir);
        data.clear();
    }

    async function openSaves(M) {
        M.FS.mkdirTree(page.saveDir);
        try {
            M.FS.mount(M.IDBFS, {}, page.saveDir);
            await new Promise((ok, no) => M.FS.syncfs(true, e => e ? no(e) : ok()));
            lasting = true;
            putBack();
            setInterval(saveWritten, 1500);
        } catch (e) { console.warn('saves do not last in this browser window: ' + (e.message || e)); }
    }

    function soundNeedsClick() {
        if (query.has('autostart') || navigator.userActivation && navigator.userActivation.hasBeenActive) return false;
        const A = window.AudioContext || window.webkitAudioContext;
        if (!A) return false;
        try {
            const c = new A();
            contexts.splice(contexts.indexOf(c), 1);
            const no = c.state === 'suspended';
            c.close().catch(() => { });
            return no;
        } catch (e) { return false; }
    }
    const clicked = () => new Promise(done => {
        const b = $('play');
        b.textContent = touchScreen ? 'Tap to play' : 'Click to play';
        b.hidden = false;
        $('bar').hidden = $('status').hidden = true;
        b.focus({ preventScroll: true });
        $('loading').onclick = () => {      // anywhere; the keyboard reaches the button
            $('loading').onclick = null;
            b.hidden = true;
            $('bar').hidden = $('status').hidden = false;
            done();
        };
    });
    const paint = () => new Promise(f => requestAnimationFrame(() => setTimeout(f)));

    let frames = 0, shown = false;
    function frame(now) {
        if (!running) return;
        requestAnimationFrame(frame);
        measure(now);
        let alive;
        try { alive = page.module._ElintriaPlayer_Frame(); }
        catch (e) { fail('The game stopped', describe(e), details(e)); return; }
        if (!shown && page.module._ElintriaPlayer_Loading() >= 1 && ++frames === 2) {       // the first picture is on the canvas
            shown = true;
            $('loading').classList.add('done');
            setTimeout(() => { $('loading').hidden = true; }, 400);
            console.log('first picture after ' + (performance.now() / 1000).toFixed(1) + ' s');
        }
        if (!alive) end();
    }
    function end() {
        running = false;
        try { page.module._ElintriaPlayer_Stop(); } catch (e) { console.error(e); }
        save();
        if (document.fullscreenElement) document.exitFullscreen().catch(() => { });
        box('The game has ended', 'You can close this page.', { buttons: [['Play again', () => { location.reload(); return false; }]] });
    }

    // The display's rate, from the shortest usual time between two frames.
    let before = 0, times = [];
    const RATES = [30, 48, 50, 60, 72, 75, 90, 100, 120, 144, 165, 180, 200, 240, 360];
    function measure(now) {
        if (before && now > before) times.push(now - before);
        before = now;
        if (times.length < 90) return;
        times.sort((a, b) => a - b);
        const rate = 1000 / times[20];
        refresh = RATES.reduce((a, b) => Math.abs(b - rate) < Math.abs(a - rate) ? b : a);
        times = [];
    }

    async function main() {
        const no = missing();
        if (no) { fail('This browser cannot run the game', no); return; }
        layout();
        canvas.addEventListener('webglcontextlost', e => {
            e.preventDefault();
            if (running) fail('The graphics stopped', 'The browser took the graphics device away from the game (another program may be using it heavily, or its driver was restarted). Reload the page to play on.');
        });

        let what = 'The game could not be loaded';
        try {
            const { rt, data } = await load();
            what = 'The game could not start';
            const M = page.module = rt.Module;
            unpack(M.FS, data);
            await openSaves(M);
            if (soundNeedsClick()) await clicked();

            status('Starting');
            progress(0.95);
            await paint();
            const code = await rt.runMain();
            if (code !== 1) throw new Error('the C# runtime did not start (' + code + ')');
            applySize();
            running = true;
            M._ElintriaWeb_Init();
            if (!M.ccall('ElintriaPlayer_Start', 'number', ['string'], [page.gameDir])) {
                fail(what, lastMessage || 'The details have the reason.', details(null));
                return;
            }
            // In another site's page only a click may bring the keyboard here.
            if (window === window.top || navigator.userActivation && navigator.userActivation.hasBeenActive) canvas.focus({ preventScroll: true });
            requestAnimationFrame(frame);
        } catch (e) {
            fail(what, describe(e), details(e));
        }
    }
    main();
})();
