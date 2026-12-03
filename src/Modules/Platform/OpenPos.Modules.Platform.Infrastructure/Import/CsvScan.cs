// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Import;

/// <summary>What one pass over a ZIP entry yields: its size, SHA-256 and, for a CSV, its header columns and number of records.</summary>
/// <param name="Bytes">The size of the entry.</param>
/// <param name="Sha256">The SHA-256 (lowercase hexadecimal).</param>
/// <param name="Header">The column names of the first CSV line (empty when the scan was not a CSV scan).</param>
/// <param name="Rows">The CSV records after the header.</param>
internal sealed record CsvScan(long Bytes, string Sha256, IReadOnlyList<string> Header, long Rows)
{
    private const int MaxHeaderBytes = 65536;

    /// <summary>Reads an entry once, hashing it and, when asked, parsing the CSV structure (quoted fields may contain line breaks).</summary>
    /// <param name="entry">The ZIP entry.</param>
    /// <param name="csv">Whether to read the header and count the records.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The scan.</returns>
    public static async Task<CsvScan> ReadAsync(ZipArchiveEntry entry, bool csv, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var stream = entry.Open();
        var buffer = new byte[81920];
        var headerBytes = new MemoryStream();
        var headerDone = false;
        var inQuotes = false;
        var lineHasContent = false;
        long records = 0;
        long bytes = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            bytes += read;
            if (!csv)
            {
                continue;
            }

            for (var index = 0; index < read; index++)
            {
                var current = buffer[index];
                if (!headerDone && headerBytes.Length < MaxHeaderBytes)
                {
                    headerBytes.WriteByte(current);
                }

                if (current == (byte)'"')
                {
                    inQuotes = !inQuotes;
                }

                if (current == (byte)'\n' && !inQuotes)
                {
                    if (lineHasContent)
                    {
                        records++;
                        headerDone = true;
                    }

                    lineHasContent = false;
                }
                else if (current != (byte)'\r')
                {
                    lineHasContent = true;
                }
            }
        }

        if (lineHasContent)
        {
            records++;
        }

        var header = csv ? ParseHeader(Encoding.UTF8.GetString(headerBytes.ToArray())) : [];
        return new CsvScan(bytes, Convert.ToHexStringLower(hash.GetHashAndReset()), header, Math.Max(records - 1, 0));
    }

    private static List<string> ParseHeader(string text)
    {
        var line = text.Split('\n')[0].TrimEnd('\r').TrimStart('﻿');
        var columns = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            if (character == '"' && quoted && index + 1 < line.Length && line[index + 1] == '"')
            {
                current.Append('"');
                index++;
            }
            else if (character == '"')
            {
                quoted = !quoted;
            }
            else if (character == ',' && !quoted)
            {
                columns.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(character);
            }
        }

        if (line.Length > 0)
        {
            columns.Add(current.ToString());
        }

        return columns;
    }
}
