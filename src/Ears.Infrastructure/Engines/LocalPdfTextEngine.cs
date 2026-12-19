using System.Diagnostics;
using System.Text;
using Ears.Application.Abstractions;
using Ears.Domain.Invoices;
using UglyToad.PdfPig;

namespace Ears.Infrastructure.Engines;

/// <summary>
/// Offline engine: reads the text layer of a digital PDF with PdfPig. No Azure needed, no field extraction.
/// Used to check that a PDF is text-based and to develop vendor adapters against plain text.
/// Scanned PDFs return no text and must go through an Azure engine (OCR).
/// </summary>
public sealed class LocalPdfTextEngine : IDocumentAnalysisEngine
{
    public string Name => "LocalPdfText";

    public Task<EngineResult> AnalyzeAsync(byte[] pdf, CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        using var document = PdfDocument.Open(pdf);
        var text = new StringBuilder();
        foreach (var page in document.GetPages())
        {
            text.AppendLine($"--- page {page.Number} ---");
            foreach (var line in page.GetWords().GroupBy(w => Math.Round(w.BoundingBox.Bottom / 3)).OrderByDescending(g => g.Key))
                text.AppendLine(string.Join(" ", line.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text)));
        }

        var invoice = new StandardInvoice { PageCount = document.NumberOfPages };
        return Task.FromResult(new EngineResult(Name, invoice, text.ToString(), null, sw.Elapsed));
    }
}
