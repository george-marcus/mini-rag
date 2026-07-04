using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Wordprocessing;
using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Documents.Contracts;
using UglyToad.PdfPig;

namespace MiniRag.Infrastructure.Features.Documents.Services;

public sealed class FileDocumentExtractor : IDocumentExtractor
{
    private readonly IFileStorage _fileStorage;

    public FileDocumentExtractor(IFileStorage fileStorage) => _fileStorage = fileStorage;

    public async Task<IReadOnlyList<LoadedDocument>?> LoadAsync(int projectId, string fileId, CancellationToken cancellationToken = default)
    {
        var projectPath = _fileStorage.GetProjectPath(projectId);
        var filePath = Path.Combine(projectPath, fileId);
        if (!File.Exists(filePath))
        {
            return null;
        }

        var ext = Path.GetExtension(fileId);

        if (string.Equals(ext, ProcessingExtension.Txt, StringComparison.OrdinalIgnoreCase))
        {
            var text = await File.ReadAllTextAsync(filePath, System.Text.Encoding.UTF8, cancellationToken);
            return new List<LoadedDocument>
            {
                new(text, new Dictionary<string, object?> { [ChunkMetadataKeys.Source] = filePath }),
            };
        }

        if (string.Equals(ext, ProcessingExtension.Pdf, StringComparison.OrdinalIgnoreCase))
        {
            var docs = new List<LoadedDocument>();
            var bytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
            using var pdf = PdfDocument.Open(bytes);
            foreach (var page in pdf.GetPages())
            {
                docs.Add(new LoadedDocument(page.Text, new Dictionary<string, object?>
                {
                    [ChunkMetadataKeys.Source] = filePath,
                    [ChunkMetadataKeys.Page] = page.Number,
                }));
            }
            return docs;
        }

        if (string.Equals(ext, ProcessingExtension.Docx, StringComparison.OrdinalIgnoreCase))
        {
            var bytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
            return ExtractWord(bytes, filePath);
        }

        if (string.Equals(ext, ProcessingExtension.Xlsx, StringComparison.OrdinalIgnoreCase))
        {
            var bytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
            return ExtractSpreadsheet(bytes, filePath);
        }

        return null;
    }

    private static IReadOnlyList<LoadedDocument> ExtractWord(byte[] bytes, string filePath)
    {
        using var stream = new MemoryStream(bytes);
        using var doc = WordprocessingDocument.Open(stream, false);

        var body = doc.MainDocumentPart?.Document.Body;
        if (body is null)
        {
            return new List<LoadedDocument>();
        }

        var text = string.Join('\n', body.Descendants<Paragraph>()
            .Select(p => p.InnerText)
            .Where(t => !string.IsNullOrWhiteSpace(t)));

        return new List<LoadedDocument>
        {
            new(text, new Dictionary<string, object?> { [ChunkMetadataKeys.Source] = filePath }),
        };
    }

    private static IReadOnlyList<LoadedDocument> ExtractSpreadsheet(byte[] bytes, string filePath)
    {
        using var stream = new MemoryStream(bytes);
        using var doc = SpreadsheetDocument.Open(stream, false);

        var workbookPart = doc.WorkbookPart;
        var sheets = workbookPart?.Workbook.Sheets?.Elements<Sheet>();
        if (workbookPart is null || sheets is null)
        {
            return new List<LoadedDocument>();
        }

        var sharedStrings = workbookPart.SharedStringTablePart?.SharedStringTable;
        var docs = new List<LoadedDocument>();

        foreach (var sheet in sheets)
        {
            if (sheet.Id?.Value is null || workbookPart.GetPartById(sheet.Id.Value) is not WorksheetPart worksheetPart)
                continue;

            var lines = worksheetPart.Worksheet.Descendants<Row>()
                .Select(row => string.Join('\t', row.Elements<Cell>().Select(c => ResolveCellText(c, sharedStrings))))
                .Where(line => !string.IsNullOrWhiteSpace(line));

            docs.Add(new LoadedDocument(string.Join('\n', lines), new Dictionary<string, object?>
            {
                [ChunkMetadataKeys.Source] = filePath,
                [ChunkMetadataKeys.Sheet] = sheet.Name?.Value,
            }));
        }

        return docs;
    }

    private static string ResolveCellText(Cell cell, SharedStringTable? sharedStrings)
    {
        var value = cell.CellValue?.InnerText ?? string.Empty;

        if (cell.DataType?.Value == CellValues.SharedString
            && sharedStrings is not null
            && int.TryParse(value, out var index)
            && index >= 0 && index < sharedStrings.ChildElements.Count)
        {
            return sharedStrings.ChildElements[index].InnerText;
        }

        return value;
    }
}
