# Independent record counter for MDF 4 bus logging files (e.g. CSS Electronics CANedge).
# Walks the record IDs of each data group's DT block; for unfinalized files ("UnFinMF")
# the last DT block runs to the end of the file. Prints the record count of every
# non-VLSD channel group in file order (VLSD groups are excluded like Mdf4.Channels does).
#
#   python3 mdf4_record_counts.py file.MF4
import struct
import sys

f = open(sys.argv[1], 'rb').read()
unfinalized = f[0:3] == b'UnF'


def blk(a):
    length, n = struct.unpack_from('<QQ', f, a + 8)
    links = struct.unpack_from('<%dQ' % n, f, a + 24)
    return f[a + 2:a + 4].decode(), length, links, f[a + 24 + 8 * n:a + length]


def data_groups():
    dg = blk(64)[2][0]
    while dg:
        _, _, links, data = blk(dg)
        yield links, data
        dg = links[0]


last_dt = max((links[2] for links, _ in data_groups() if links[2] and blk(links[2])[0] == 'DT'), default=0)
out = []
for links, data in data_groups():
    id_size = data[0]
    groups, order = {}, []
    cg = links[1]
    while cg:
        _, _, cl, cd = blk(cg)
        record_id, cycles, flags = struct.unpack_from('<QQH', cd, 0)
        data_bytes, inval_bytes = struct.unpack_from('<II', cd, 24)
        groups[record_id] = (flags & 1, data_bytes + inval_bytes, cycles)
        order.append(record_id)
        cg = cl[0]

    counts = {r: 0 for r in order}
    if links[2] and unfinalized:
        block_type, length, _, _ = blk(links[2])
        assert block_type == 'DT', block_type
        p = links[2] + 24
        end = len(f) if links[2] == last_dt else links[2] + length
        while p + id_size <= end:
            record_id = int.from_bytes(f[p:p + id_size], 'little')
            p += id_size
            if record_id not in groups:
                break
            vlsd, size, _ = groups[record_id]
            if vlsd:
                size = struct.unpack_from('<I', f, p)[0]
                p += 4
            if p + size > end:
                break
            p += size
            counts[record_id] += 1

    out += [counts[r] if unfinalized else groups[r][2] for r in order if not groups[r][0]]

print(' '.join(map(str, out)))
