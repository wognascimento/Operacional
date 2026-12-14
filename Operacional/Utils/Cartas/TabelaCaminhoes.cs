using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;

namespace Operacional.Utils.Cartas;

internal static class TabelaCaminhoes
{
    internal static void Preencher(ZipArchive zip, string json)
    {
        var linhas = JsonSerializer.Deserialize<string?[][]>(json);
        if (linhas == null || linhas.Length == 0 || linhas.Any(l => l.Length != 6))
            throw new InvalidDataException("Dados dos caminhões incompletos.");
        var entrada = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException("Documento inválido.");
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        XDocument doc;
        using (var leitura = entrada.Open()) doc = XDocument.Load(leitura, LoadOptions.PreserveWhitespace);
        var tabela = doc.Descendants(w + "tbl").Single(t => t.Value.Contains("Transportador") && t.Value.Contains("Caminhão"));
        var cabecalho = tabela.Elements(w + "tr").First();
        var modelo = tabela.Elements(w + "tr").Skip(1).Single();
        var props = cabecalho.Element(w + "trPr");
        if (props == null) cabecalho.AddFirst(props = new XElement(w + "trPr"));
        props.SetElementValue(w + "tblHeader", "");
        // O modelo antigo contém um campo C03 isolado antes da tabela.
        var anterior = tabela.ElementsBeforeSelf(w + "p").LastOrDefault();
        if (anterior != null && anterior.Descendants(w + "instrText").Any(i => i.Value.Contains("MERGEFIELD \"c3\"")))
            anterior.Remove();
        foreach (var valores in linhas)
        {
            var linha = new XElement(modelo);
            var celulas = linha.Elements(w + "tc").ToArray();
            if (celulas.Length != 6) throw new InvalidDataException("A tabela de caminhões deve ter seis colunas.");
            for (int i = 0; i < celulas.Length; i++)
            {
                var p = celulas[i].Element(w + "p")!;
                celulas[i].Elements().Where(e => e.Name != w + "tcPr").Remove();
                celulas[i].Add(new XElement(w + "p", p.Element(w + "pPr"),
                    new XElement(w + "r", new XElement(w + "t", valores[i] ?? ""))));
            }
            modelo.AddBeforeSelf(linha);
        }
        modelo.Remove();
        using var escrita = entrada.Open();
        escrita.SetLength(0);
        doc.Save(escrita, SaveOptions.DisableFormatting);
    }
}
