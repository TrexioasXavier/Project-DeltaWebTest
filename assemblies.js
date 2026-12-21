// Which .NET assemblies a game needs. The template carries all of them (about
// 170, most never used); the page reads the references out of the game's own
// script assemblies and downloads only what those reach. Ports/web/link.py
// runs the same reader over the framework to make framework.json.
(function (root) {
    'use strict';

    // Names an assembly file (a .dll) refers to: its AssemblyRef table.
    // Returns [] for anything that is not a managed assembly.
    function assemblyRefs(buffer) {
        const v = new DataView(buffer.buffer ? buffer.buffer : buffer, buffer.byteOffset || 0, buffer.byteLength);
        const u16 = o => v.getUint16(o, true), u32 = o => v.getUint32(o, true);
        try {
            if (u16(0) !== 0x5A4D) return [];
            const pe = u32(0x3C);
            if (u32(pe) !== 0x4550) return [];
            const sections = u16(pe + 6), opt = pe + 24, optSize = u16(pe + 20);
            const dirs = opt + (u16(opt) === 0x20B ? 112 : 96);
            const cliRva = u32(dirs + 14 * 8);
            if (!cliRva) return [];
            const at = rva => {
                for (let i = 0, s = opt + optSize; i < sections; i++, s += 40) {
                    const start = u32(s + 12), size = Math.max(u32(s + 8), u32(s + 16));
                    if (rva >= start && rva < start + size) return rva - start + u32(s + 20);
                }
                throw new Error('rva');
            };
            const meta = at(u32(at(cliRva) + 8));
            if (u32(meta) !== 0x424A5342) return [];

            let p = meta + 16 + u32(meta + 12) + 2, tables = 0, strings = 0;
            for (let n = u16(p), o = p + 2; n > 0; n--) {
                const start = meta + u32(o);
                let name = '', q = o + 8;
                for (; v.getUint8(q); q++) name += String.fromCharCode(v.getUint8(q));
                if (name === '#~' || name === '#-') tables = start;
                if (name === '#Strings') strings = start;
                o = o + 8 + ((name.length + 4) & ~3);
            }
            if (!tables || !strings) return [];

            const heaps = v.getUint8(tables + 6), S = heaps & 1 ? 4 : 2, G = heaps & 2 ? 4 : 2, B = heaps & 4 ? 4 : 2;
            const rows = new Array(64).fill(0);
            let o = tables + 24;
            for (let t = 0; t < 64; t++)
                if (u32(tables + 8 + (t >> 5) * 4) >>> (t & 31) & 1) { rows[t] = u32(o); o += 4; }
            const T = t => rows[t] < 65536 ? 2 : 4;
            const C = (bits, ...of) => Math.max(...of.map(t => rows[t])) < (65536 >> bits) ? 2 : 4;
            const typeDefOrRef = () => C(2, 0x02, 0x01, 0x1B);
            const hasConst = () => C(2, 0x04, 0x08, 0x17);
            const hasAttr = () => C(5, 0x06, 0x04, 0x01, 0x02, 0x08, 0x09, 0x0A, 0x00, 0x0E, 0x17, 0x14, 0x11, 0x1A, 0x1B, 0x20, 0x23, 0x26, 0x27, 0x28, 0x2A, 0x2C, 0x2B);
            const methodDefOrRef = () => C(1, 0x06, 0x0A);
            // The bytes of a row of every table before AssemblyRef (ECMA-335 II.22).
            const size = {
                0x00: () => 2 + S + 3 * G, 0x01: () => C(2, 0x00, 0x1A, 0x23, 0x01) + 2 * S,
                0x02: () => 4 + 2 * S + typeDefOrRef() + T(0x04) + T(0x06), 0x03: () => T(0x04),
                0x04: () => 2 + S + B, 0x05: () => T(0x06), 0x06: () => 8 + S + B + T(0x08), 0x07: () => T(0x08),
                0x08: () => 4 + S, 0x09: () => T(0x02) + typeDefOrRef(), 0x0A: () => C(3, 0x02, 0x01, 0x1A, 0x06, 0x1B) + S + B,
                0x0B: () => 2 + hasConst() + B, 0x0C: () => hasAttr() + C(3, 0x06, 0x0A) + B,
                0x0D: () => C(1, 0x04, 0x08) + B, 0x0E: () => 2 + C(2, 0x02, 0x06, 0x20) + B,
                0x0F: () => 6 + T(0x02), 0x10: () => 4 + T(0x04), 0x11: () => B, 0x12: () => T(0x02) + T(0x14), 0x13: () => T(0x14),
                0x14: () => 2 + S + typeDefOrRef(), 0x15: () => T(0x02) + T(0x17), 0x16: () => T(0x17), 0x17: () => 2 + S + B,
                0x18: () => 2 + T(0x06) + C(1, 0x14, 0x17), 0x19: () => T(0x02) + 2 * methodDefOrRef(), 0x1A: () => S, 0x1B: () => B,
                0x1C: () => 2 + C(1, 0x04, 0x06) + S + T(0x1A), 0x1D: () => 4 + T(0x04), 0x1E: () => 8, 0x1F: () => 4,
                0x20: () => 16 + B + 2 * S, 0x21: () => 4, 0x22: () => 12
            };
            for (let t = 0; t < 0x23; t++) if (rows[t]) o += rows[t] * size[t]();
            const refs = [];
            for (let i = 0, row = 12 + 2 * B + 2 * S; i < rows[0x23]; i++, o += row) {
                let q = strings + (S === 4 ? u32(o + 12 + B) : u16(o + 12 + B)), bytes = [];
                for (; v.getUint8(q); q++) bytes.push(v.getUint8(q));
                refs.push(new TextDecoder().decode(new Uint8Array(bytes)));
            }
            return refs;
        } catch (e) { return []; }
    }

    // |framework| is framework.json's table (name -> size, refs); |wanted| the
    // first names. Returns every framework assembly they reach.
    function closure(framework, wanted) {
        const need = new Set(), todo = [...wanted];
        while (todo.length) {
            const n = todo.pop();
            if (need.has(n) || !framework[n]) continue;
            need.add(n);
            todo.push(...framework[n].refs);
        }
        return need;
    }

    root.ElintriaAssemblies = { assemblyRefs, closure };
})(typeof window !== 'undefined' ? window : globalThis);
