using ClosedXML.Excel;
using Npgsql;
using System.Text.Json;

namespace Operacional.Utils;

internal static class ManutencaoExcel
{
    private const string Sql = """
        SELECT p.*,
            coalesce((SELECT jsonb_agg(jsonb_build_object('funcao', pm.funcao, 'qtd', pm.qtd)
                ORDER BY pm.funcao, pm.qtd)
                FROM operacional.tbl_pessoas_manutencao pm WHERE pm.id_programacao=p.id), '[]')::text AS funcoes,
            coalesce((SELECT jsonb_agg(jsonb_build_object('id_solicitacao', s.id, 'solicitado', s.tipo,
                'item', s.item, 'solicitacao', s.solicitacao, 'fotos',
                coalesce((SELECT jsonb_agg(f.caminho_imagem ORDER BY f.caminho_imagem)
                    FROM operacional.tbl_solicitacao_manutencao_foto f
                    WHERE f.id_solicitacao=s.id AND f.caminho_imagem IS NOT NULL), '[]'))
                ORDER BY s.id)
                FROM operacional.tbl_solicitacao_manutencao s WHERE s.id_programacao=p.id), '[]')::text AS solicitacoes
        FROM operacional.tbl_programacao_manutencao p ORDER BY p.id
        """;

    internal static void Exportar(string conexao, string caminho)
    {
        using var livro = new XLWorkbook();
        var geral = livro.AddWorksheet("Programação");
        var funcoes = livro.AddWorksheet("Funções");
        var pedidos = livro.AddWorksheet("Solicitações");
        var fotos = livro.AddWorksheet("Fotos");
        Linha(funcoes, 1, "ID programação", "Sigla", "Data", "Função", "Quantidade");
        Linha(pedidos, 1, "ID programação", "Sigla", "Data", "ID solicitação", "Solicitado", "Item", "Solicitação", "Fotos");
        Linha(fotos, 1, "ID programação", "Sigla", "Data", "ID solicitação", "Foto", "Caminho");
        int g = 1, f = 1, s = 1, t = 1;
        var colunas = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        using (var db = new NpgsqlConnection(conexao))
        {
            db.Open();
            using var cmd = new NpgsqlCommand(Sql, db) { CommandTimeout = 120 };
            using var r = cmd.ExecuteReader();
            int n = r.FieldCount - 2;
            for (int i = 0; i < n; i++) geral.Cell(1, i + 1).Value = r.GetName(i);
            string[] extras = ["Pessoas (funções)", "Nº solicitações", "Nº fotos", "Solicitações"];
            for (int i = 0; i < extras.Length; i++) geral.Cell(1, n + i + 1).Value = extras[i];
            while (r.Read())
            {
                g++;
                for (int i = 0; i < n; i++) Valor(geral.Cell(g, i + 1), r[i]);
                var id = r["id"];
                var sigla = r["shopp"];
                var data = r["data"];
                using var pessoas = JsonDocument.Parse(r.GetString(n));
                using var solicitacoes = JsonDocument.Parse(r.GetString(n + 1));
                var totais = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (var pessoa in pessoas.RootElement.EnumerateArray())
                {
                    string nome = pessoa.GetProperty("funcao").ToString().Trim();
                    if (nome.Length == 0) nome = "Sem função";
                    var quantidade = pessoa.GetProperty("qtd");
                    double qtd = quantidade.ValueKind == JsonValueKind.Null ? 0 : quantidade.GetDouble();
                    Linha(funcoes, ++f, id, sigla, data, nome, qtd);
                    if (!colunas.ContainsKey(nome))
                    {
                        colunas[nome] = n + extras.Length + colunas.Count + 1;
                        geral.Cell(1, colunas[nome]).Value = nome;
                    }
                    totais[nome] = totais.GetValueOrDefault(nome) + qtd;
                }
                foreach (var (nome, qtd) in totais) geral.Cell(g, colunas[nome]).Value = qtd;
                var resumo = new List<string>();
                int inicioFotos = t;
                foreach (var pedido in solicitacoes.RootElement.EnumerateArray())
                {
                    var codigo = pedido.GetProperty("id_solicitacao").GetInt64();
                    var descricao = pedido.GetProperty("solicitacao").ToString();
                    var arquivos = pedido.GetProperty("fotos");
                    Linha(pedidos, ++s, id, sigla, data, codigo, pedido.GetProperty("solicitado").ToString(),
                        pedido.GetProperty("item").ToString(), descricao, arquivos.GetArrayLength());
                    resumo.Add($"{resumo.Count + 1}. {descricao}");
                    int indice = 0;
                    foreach (var foto in arquivos.EnumerateArray())
                    {
                        string caminhoFoto = foto.ToString().Trim();
                        Linha(fotos, ++t, id, sigla, data, codigo, $"Foto {++indice}", caminhoFoto);
                        if (Uri.TryCreate(caminhoFoto, UriKind.Absolute, out var uri) &&
                            (uri.IsFile || uri.Scheme is "http" or "https"))
                            fotos.Cell(t, 5).SetHyperlink(new XLHyperlink(uri));
                    }
                }
                geral.Cell(g, n + 1).Value = totais.Values.Sum();
                geral.Cell(g, n + 2).Value = resumo.Count;
                geral.Cell(g, n + 3).Value = t - inicioFotos;
                var texto = string.Join("\n", resumo);
                geral.Cell(g, n + 4).Value = texto.Length <= 32767 ? texto : "Consulte a aba Solicitações.";
            }
            geral.Column(n + 4).Width = 55;
            geral.Column(n + 4).Style.Alignment.WrapText = true;
        }
        pedidos.Column(7).Width = 60;
        pedidos.Column(7).Style.Alignment.WrapText = true;
        fotos.Column(6).Width = 75;
        foreach (var aba in livro.Worksheets)
        {
            aba.SheetView.FreezeRows(1);
            var faixa = aba.RangeUsed()!;
            faixa.SetAutoFilter();
            var topo = faixa.FirstRow().Style;
            topo.Font.Bold = true;
            topo.Font.FontColor = XLColor.White;
            topo.Fill.BackgroundColor = XLColor.FromHtml("#245783");
            foreach (var coluna in aba.ColumnsUsed())
                if (coluna.Width < 15) coluna.Width = Math.Clamp(coluna.Cell(1).GetString().Length + 6, 16, 42);
        }
        livro.SaveAs(caminho);
    }

    private static void Linha(IXLWorksheet aba, int linha, params object[] valores)
    {
        for (int i = 0; i < valores.Length; i++) Valor(aba.Cell(linha, i + 1), valores[i]);
    }

    private static void Valor(IXLCell celula, object valor)
    {
        if (valor is DBNull) return;
        if (valor is DateOnly dia) valor = dia.ToDateTime(TimeOnly.MinValue);
        if (valor is TimeOnly hora) valor = hora.ToTimeSpan();
        celula.Value = XLCellValue.FromObject(valor);
        if (valor is DateTime data)
            celula.Style.DateFormat.Format = data.TimeOfDay == TimeSpan.Zero ? "dd/mm/yyyy" : "dd/mm/yyyy hh:mm";
    }
}
