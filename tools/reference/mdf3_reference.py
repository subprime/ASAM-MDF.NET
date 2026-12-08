# Independent MDF 3.x reference decoder (sorted data, integer/float signals, linear/identity conversions)
import struct, sys, numpy as np
f = open(sys.argv[1], 'rb').read()
bo = '<' if struct.unpack_from('<H', f, 24)[0] == 0 else '>'
def u16(a): return struct.unpack_from(bo+'H', f, a)[0]
def u32(a): return struct.unpack_from(bo+'I', f, a)[0]
def hdr(a, idn):
    assert f[a:a+2] == idn, (a, f[a:a+2], idn); return u16(a+2)
hdr(64, b'HD'); dg = u32(68); g = 0; out = []
while dg:
    hdr(dg, b'DG'); nxt, cg, tr, data = u32(dg+4), u32(dg+8), u32(dg+12), u32(dg+16)
    nrec_ids = u16(dg+22); assert nrec_ids == 0
    size = hdr(cg, b'CG'); cgnext, cn = u32(cg+4), u32(cg+8); recsize, nrec = u16(cg+20), u32(cg+22)
    raw = np.frombuffer(f, dtype=np.uint8, count=recsize*nrec, offset=data).reshape(nrec, recsize)
    while cn:
        csize = hdr(cn, b'CN'); cnext, cc = u32(cn+4), u32(cn+8)
        name = f[cn+26:cn+58].split(b'\0')[0].decode('latin1')
        start, bits, st = u16(cn+186), u16(cn+188), u16(cn+190)
        addbyte = u16(cn+226) if csize >= 228 else 0
        bitpos = start + 8*addbyte; byte0 = bitpos // 8; shift = bitpos % 8
        nbytes = (shift + bits + 7) // 8
        if st in (2, 3) and shift == 0 and bits in (32, 64):
            v = raw[:, byte0:byte0+bits//8].copy().view(bo+('f4' if bits == 32 else 'f8'))[:, 0].astype(np.float64)
        else:
            assert st in (0, 1), st
            acc = np.zeros(nrec, dtype=np.uint64)
            for i in range(nbytes):
                k = i if bo == '<' else nbytes-1-i
                acc |= raw[:, byte0+k].astype(np.uint64) << np.uint64(8*i)
            acc = (acc >> np.uint64(shift)) & np.uint64((1 << bits) - 1 if bits < 64 else 0xFFFFFFFFFFFFFFFF)
            if st == 1:
                sign = np.uint64(1 << (bits-1))
                v = (acc.astype(np.int64) - ((acc & sign) << np.uint64(1)).astype(np.int64)).astype(np.float64)
            else:
                v = acc.astype(np.float64)
        if cc:
            hdr(cc, b'CC'); ctype, npar = u16(cc+42), u16(cc+44)
            if ctype == 0:
                p1, p2 = struct.unpack_from(bo+'dd', f, cc+46); v = v*p2 + p1
            elif ctype != 65535:
                raise SystemExit('conversion type %d not covered' % ctype)
        s = float(np.sum(v))
        out.append((g, name, nrec, s, float(v.min()), float(v.max()), float(v[0]), float(v[-1])))
        cn = cnext
    assert cgnext == 0
    dg = nxt; g += 1
for o in out: print(';'.join([str(o[0]), o[1], str(o[2])] + [repr(x) for x in o[3:]]))
