# ASAM-MDF

[![Join the chat at https://gitter.im/ASAM-MDF-NET/Lobby](https://badges.gitter.im/ASAM-MDF-NET/Lobby.svg)](https://gitter.im/ASAM-MDF-NET/Lobby?utm_source=badge&utm_medium=badge&utm_campaign=pr-badge&utm_content=badge)

A .NET implementation of a reader for the ASAM MDF (Measurement Data Format) standard,
the file format used for measurement data in the automotive domain.

Targets `netstandard2.0` and `net8.0`.

## Supported

### MDF 4.x (`ASAM.MDF.Libary.V4`)

* Blocks: ID, HD, TX, MD, FH, DG, CG, CN, CC, SI, AT (incl. compressed embedded data), EV
* Data: DT, DL, HL, DZ (deflate and transposition + deflate), sorted and unsorted data groups
  (record ID size 1, 2, 4, 8), VLSD channels (SD blocks or VLSD channel groups), invalidation bits,
  virtual master channels, structure channels (CN composition, e.g. `CAN_DataFrame.ID` of bus
  logging files; members are listed in `Channels`), unfinalized files ("UnFinMF": records are
  counted and read until the end of data, an open last DT block and a partially written last
  record are tolerated)
* Data types: unsigned/signed integers (LE/BE, any bit offset), IEEE floats (16, 32 and 64 bit),
  complex numbers (2 x 16/32/64 bit floats, `ChannelBlock4.ReadComplex()`), Latin-1/UTF-8/UTF-16 strings, byte arrays
* Conversions: 1:1, linear, rational, algebraic, value to value (with/without interpolation),
  value range to value, value to text, value range to text, text to value, text to text, bitfield text table
* Verified against real CAN/LIN bus logging files of the CSS Electronics CANedge (MDF 4.11, finalized and unfinalized)
* Maximum length (MLSD) channels: strings and byte arrays whose length is given by a size channel
* Channel arrays (CA): CN template and DG template storage, any number of dimensions, row or
  column oriented layout, fixed axes and axis conversions; the elements (`Map[i][j]`) are listed in
  `Channels` after the template channel (`ChannelBlock4.ArrayElements`, `GetArrayElement`)
* MDF 4.2 column oriented storage: DV/DI blocks (also compressed in DZ), LD lists (also behind HL),
  remote master channel groups (`ChannelGroupBlock4.RemoteMasterGroup`)
* Not supported: CG template channel arrays

### MDF 2.x / 3.x

* MDF 2.x / 3.x block structure: ID, HD, TX, PR, DG, CG, CN, CC, CE, CD, TR, SR
* Little and big endian files, code pages (via `System.Text.Encoding.CodePages`)
* Reading sample data: sorted and unsorted data blocks, bit fields, all integer and IEEE float types, strings, byte arrays
* All MDF 3 conversions: linear, tabular (with/without interpolation), polynomial, exponential, logarithmic, rational, ASAM-MCD2 text formula, text table, text range table

## Validation with real measurement data

Besides the unit tests with synthetic files, the reader is validated against public files written
by third-party tools. They are not part of the repository; `tools/sample-data/fetch.sh` downloads
them from pinned commits (SHA-256 verified):

| File | Format | Source |
|---|---|---|
| `test_mdf3.mdf` (176 MB, 183 data groups, 36,424 channels) | MDF 3.10 | [ratal/mdfr](https://github.com/ratal/mdfr) |
| `ASAP2_Demo_V171.mf4` (Vector CANape, all ASAP2 conversion types) | MDF 4.10 | [danielhrisca/asammdf](https://github.com/danielhrisca/asammdf) |
| 4 CANedge CAN/LIN logs (finalized and unfinalized) | MDF 4.11 | [CSS-Electronics/api-examples](https://github.com/CSS-Electronics/api-examples) |

```bash
tools/sample-data/fetch.sh
MDF_SAMPLE_DATA=sample-data dotnet test
```

Without the files the `RealData` tests are skipped. The expected values come from the independent
reference decoders in [`tools/reference`](tools/reference). CI runs these tests in the `real-data` job.

## Usage

```csharp
using ASAM.MDF.Libary;

using var file = MdfFile.Open("recording.mf4");   // detects MDF 3 or MDF 4
foreach (var channel in file.Channels)
{
    double[] time = channel.ReadTime();      // master channel of the same group
    if (!channel.IsMaster)
        Console.WriteLine($"{channel.Name} [{channel.Unit}]: {channel.SampleCount} samples");
}
```

Low level access to the block structure:

```csharp
using var stream = File.OpenRead("recording.mdf");
var mdf = new ASAM.MDF.Libary.Mdf(stream);

foreach (var dataGroup in mdf.HDBlock.DataGroups)
    foreach (var channelGroup in dataGroup.ChannelGroups)
        foreach (var channel in channelGroup.Channels)
            Console.WriteLine($"{channel.Name} [{channel.ChannelConversion?.PhysicalUnit}]");
```

## Build and test

```bash
dotnet build ASAM.MDF.sln
dotnet test ASAM.MDF.sln
```
