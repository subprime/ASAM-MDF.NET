# Independent MDF 4 reference decoder: sorted data (DT/DL), integer/float channels,
# conversions 0 identity, 1 linear, 2 rational, 4/5 value-to-value tables, 7 value-to-text, 8 range-to-text.
import struct, sys, numpy as np
f = open(sys.argv[1], 'rb').read()
def blk(a):
    L, n = struct.unpack_from('<QQ', f, a+8)
    return f[a+2:a+4].decode(), L, struct.unpack_from('<%dQ' % n, f, a+24), f[a+24+8*n:a+L]
def tx(a): return blk(a)[3].split(b'\0')[0].decode('utf-8') if a else ''
def payload(a):
    t, L, l, d = blk(a)
    if t == 'DT': return d
    assert t == 'DL'
    n = struct.unpack_from('<I', d, 4)[0]
    return b''.join(payload(x) for x in l[1:1+n]) + (payload(l[0]) if l[0] else b'')
def text_conv(cc, raw):
    t, L, l, d = blk(cc); typ, nref, nval = d[0], *struct.unpack_from('<HH', d, 4)
    vals = struct.unpack_from('<%dd' % nval, d, 24); refs = l[4:4+nref]
    def ref(a): return '' if not a else (tx(a) if blk(a)[0] in ('TX', 'MD') else None)
    out = []
    for x in raw:
        if typ == 7:
            hit = [i for i, k in enumerate(vals) if k == x]
            out.append(ref(refs[hit[0]]) if hit else ref(refs[-1]))
        else:
            n = nval // 2; hit = None
            for i in range(n):
                lo, hi = vals[2*i], vals[2*i+1]
                if lo <= x <= hi: hit = i; break
            out.append(ref(refs[hit]) if hit is not None else ref(refs[-1]))
    return out
def num_conv(cc, v):
    if not cc: return v
    t, L, l, d = blk(cc); typ, nval = d[0], struct.unpack_from('<H', d, 6)[0]
    p = struct.unpack_from('<%dd' % nval, d, 24)
    if typ == 0: return v
    if typ == 1: return p[0] + p[1]*v
    if typ == 2:
        with np.errstate(divide='ignore', invalid='ignore'):
            return (p[0]*v*v + p[1]*v + p[2]) / (p[3]*v*v + p[4]*v + p[5])
    if typ in (4, 5):
        keys, phys = np.array(p[0::2]), np.array(p[1::2])
        if typ == 4: return np.interp(v, keys, phys)
        out = np.empty_like(v)
        for i, x in enumerate(v):
            if x <= keys[0]: out[i] = phys[0]
            elif x >= keys[-1]: out[i] = phys[-1]
            else:
                j = np.searchsorted(keys, x, side='right') - 1
                out[i] = phys[j] if x - keys[j] <= keys[j+1] - x else phys[j+1]
        return out
    if typ in (7, 8): return v  # text conversions: physical = raw
    raise SystemExit('cc %d' % typ)
dg = blk(64)[2][0]
while dg:
    _, _, dl, dd = blk(dg); assert dd[0] == 0
    cg = dl[1]; _, _, cl, cd = blk(cg)
    cycles = struct.unpack_from('<Q', cd, 8)[0]; db, ib = struct.unpack_from('<II', cd, 24)
    data = np.frombuffer(payload(dl[2]), dtype=np.uint8)[:cycles*(db+ib)].reshape(cycles, db+ib)
    cn = cl[1]
    while cn:
        _, _, l, d = blk(cn)
        ct, dt, bo = d[0], d[2], d[3]; byo, bits, fl = struct.unpack_from('<III', d, 4)
        name = tx(l[2])
        if dt > 5: print(name + ';skip'); cn = l[0]; continue
        if ct in (3, 6): v = np.arange(cycles, dtype=np.float64)
        elif dt in (4, 5):
            v = data[:, byo:byo+bits//8].copy().view(('<' if dt == 4 else '>') + ('f4' if bits == 32 else 'f8'))[:, 0].astype(np.float64)
        else:
            nb = (bo + bits + 7)//8; acc = np.zeros(cycles, dtype=np.uint64)
            for i in range(nb):
                k = i if dt in (0, 2) else nb-1-i
                acc |= data[:, byo+k].astype(np.uint64) << np.uint64(8*i)
            acc = (acc >> np.uint64(bo)) & np.uint64((1 << bits)-1)
            if dt in (2, 3):
                v = (acc.astype(np.int64) - ((acc >> np.uint64(bits-1)) << np.uint64(bits)).astype(np.int64)).astype(np.float64)
            else: v = acc.astype(np.float64)
        phys = num_conv(l[4], v)
        txt = ''
        if l[4] and blk(l[4])[3][0] in (7, 8):
            t = text_conv(l[4], v); txt = '|'.join(t[:3]) + '|' + t[-1] + '|' + str(len(set(t)))
        r = lambda x: repr(float(x))
        print(';'.join([name, str(cycles), r(np.sum(phys)), r(phys.min()), r(phys.max()), r(phys[0]), r(phys[-1]), txt]))
        cn = l[0]
    dg = dl[0]
