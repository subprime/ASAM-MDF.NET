# ASAM-MDF

[![Join the chat at https://gitter.im/ASAM-MDF-NET/Lobby](https://badges.gitter.im/ASAM-MDF-NET/Lobby.svg)](https://gitter.im/ASAM-MDF-NET/Lobby?utm_source=badge&utm_medium=badge&utm_campaign=pr-badge&utm_content=badge)

A .NET implementation of a reader for the ASAM MDF (Measurement Data Format) standard,
the file format used for measurement data in the automotive domain.

Targets `netstandard2.0` and `net8.0`.

## Supported

* MDF 2.x / 3.x block structure: ID, HD, TX, PR, DG, CG, CN, CC, CE, CD, TR, SR
* Little and big endian files, code pages (via `System.Text.Encoding.CodePages`)
* Reading sample data: sorted and unsorted data blocks, bit fields, all integer and IEEE float types, strings, byte arrays
* All MDF 3 conversions: linear, tabular (with/without interpolation), polynomial, exponential, logarithmic, rational, ASAM-MCD2 text formula, text table, text range table

## Usage

```csharp
using ASAM.MDF.Libary;

using var file = MdfFile.Open("recording.mdf");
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
