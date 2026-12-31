# What Excel writes about a person and a computer into every workbook it saves: the author's name, also of its
# notes, the folder it saved to, the company and the day. Taken out before a workbook goes into the repository.
Add-Type -AssemblyName System.IO.Compression

function Remove-Traces([string] $from, [string] $into) {
    $clean = [IO.MemoryStream]::new()
    $source = [IO.Compression.ZipFile]::OpenRead($from)
    $target = [IO.Compression.ZipArchive]::new($clean, 'Create', $true)
    try {
        foreach ($entry in $source.Entries) {
            $bytes = [IO.MemoryStream]::new()
            $read = $entry.Open()
            $read.CopyTo($bytes)
            $read.Dispose()
            $bytes = $bytes.ToArray()
            if ($entry.FullName -match '^(xl/workbook|xl/comments\d+|docProps/(core|app)|xl/pivotCache/pivotCacheDefinition\d+)\.xml$') {
                $text = [Text.Encoding]::UTF8.GetString($bytes)
                $text = $text -replace '<mc:AlternateContent[^>]*><mc:Choice Requires="x15"><x15ac:absPath.*?</mc:AlternateContent>', ''
                $text = $text -replace '(<dc:creator>|<cp:lastModifiedBy>|<author>)[^<]*', '$1Rendlio'
                $text = $text -replace '( refreshedBy=")[^"]*', '$1Rendlio'
                $text = $text -replace '(<dcterms:(?:created|modified)[^>]*>)[^<]*', '${1}2026-12-29T08:00:00Z'
                $text = $text -replace '<(Company|Manager)>[^<]*</\1>', ''
                $bytes = [Text.Encoding]::UTF8.GetBytes($text)
            }
            $new = $target.CreateEntry($entry.FullName, 'Optimal')
            $new.LastWriteTime = [DateTimeOffset]::new(1980, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
            $write = $new.Open()
            $write.Write($bytes)
            $write.Dispose()
        }
    }
    finally { $target.Dispose(); $source.Dispose() }
    [IO.File]::WriteAllBytes($into, $clean.ToArray())
}
