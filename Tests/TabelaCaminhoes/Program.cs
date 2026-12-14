using System.IO.Compression;
using System.Xml.Linq;
using Operacional.Utils.Cartas;

foreach (int n in new[] { 1, 15 })
{
    using var ms = new MemoryStream();
    ms.Write(File.ReadAllBytes("Operacional/Operacional/Modelos/MODELO_CARTA_TRANSPORTE_DESMONTAGEM.docx"));
    var dados = Enumerable.Range(1, n).Select(i => new[] { i.ToString(), "70", "02/01/2027", null, null, "A & B" });
    using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, true))
        TabelaCaminhoes.Preencher(zip, System.Text.Json.JsonSerializer.Serialize(dados));
    using var resultado = new ZipArchive(ms);
    var doc = XDocument.Load(resultado.GetEntry("word/document.xml")!.Open());
    XNamespace w = doc.Root!.Name.Namespace;
    var linhas = doc.Descendants(w + "tr").ToArray();
    if (linhas.Length != n + 1 || linhas.Last().Elements(w + "tc").Last().Value != "A & B" ||
        doc.Descendants(w + "instrText").Any(i => i.Value.Contains("\"c3\""))) throw new Exception("Tabela inválida");
    Console.WriteLine($"OK: {n} caminhões");
}
