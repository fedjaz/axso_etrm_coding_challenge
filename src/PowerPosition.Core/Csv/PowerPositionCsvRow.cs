using CsvHelper;

namespace PowerPosition.Core.Csv;

/// <summary>One row of the report; CsvHelper's source generator writes the mapping code for it.</summary>
[CsvRecord]
internal sealed partial record PowerPositionCsvRow(
    [property: CsvColumn("Local Time", Index = 0)] string LocalTime,
    [property: CsvColumn("Volume", Index = 1)] decimal Volume);
