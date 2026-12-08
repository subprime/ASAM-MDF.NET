# Reference decoders

Small, independent Python implementations (numpy only) of the parts of the MDF format that are
used by the real-data sample files. They do not share code with the .NET library and were used
to compute the expected values in `ASAM.MDF.Tests/RealData/RealDataTests.cs`.

| Script | Scope | Output |
|---|---|---|
| `mdf3_reference.py` | MDF 3.x, sorted data, integer/float signals, identity/linear conversion | per channel: data group; name; samples; sum; min; max; first; last |
| `mdf4_reference.py` | MDF 4.x, sorted data in DT/DL, integer/float signals, conversions 0, 1, 2, 4, 5, 7, 8 | per channel: name; samples; sum; min; max; first; last; text summary |
| `mdf4_record_counts.py` | MDF 4.x bus logging files (unsorted, finalized or not) | record count per non-VLSD channel group |

```bash
tools/sample-data/fetch.sh
python3 tools/reference/mdf3_reference.py sample-data/mdfr/test_mdf3.mdf
```

Results at the time of writing: all 36,424 channels of the MDF 3.10 file, all 44 numeric
channels (including value-to-text conversions) of the CANape demo file and the record counts
of all 24 CANedge sample files of CSS-Electronics/api-examples match the .NET reader.
