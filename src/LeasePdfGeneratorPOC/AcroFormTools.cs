using PdfSharpCore.Pdf;
using PdfSharpCore.Pdf.AcroForms;
using PdfSharpCore.Pdf.IO;
using System.Linq;

namespace LeasePdfGeneratorPOC;

public static class AcroFormTools
{
    public static void DumpFields(string pdfPath)
    {
        if (!File.Exists(pdfPath))
            throw new FileNotFoundException("Fillable PDF not found.", pdfPath);

        using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.ReadOnly);
        var form = doc.AcroForm;
        if (form is null)
        {
            Console.WriteLine("No AcroForm fields found.");
            return;
        }

        var fields = form.Fields.Cast<PdfAcroField>().ToList();
        if (fields.Count == 0)
        {
            Console.WriteLine("No AcroForm fields found.");
            return;
        }

        Console.WriteLine($"AcroForm fields: {fields.Count}");
        for (int i = 0; i < fields.Count; i++)
        {
            var field = fields[i];
            var fieldType = field.GetType().Name;
            var name = field.Name ?? "";
            var value = field.Value?.ToString() ?? "";
            Console.WriteLine($"{i} type={fieldType} name='{name}' value='{value}'");
        }
    }
}
