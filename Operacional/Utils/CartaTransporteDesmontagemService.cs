using Npgsql;
using NpgsqlTypes;
using Operacional.DataBase;
using System.Data;
using System.IO;

namespace Operacional.Utils;

internal static class CartaTransporteDesmontagemService
{
    private const string Consulta = """
        WITH cargas AS (
            SELECT a.sigla, trim(d.caminhao) AS numero, sum(d.volume) AS volume,
                   min(d.data_chegada_shopping) AS chegada, min(d.data_saida_shopping) AS saida,
                   min(d.data_chegada_cipolatti) AS entrega,
                   string_agg(DISTINCT nullif(trim(d.transportadora), ''), ' / ' ORDER BY nullif(trim(d.transportadora), '')) AS transportador
            FROM operacional.t_cargas_desmontagem d
            JOIN producao.t_aprovados a ON a.sigla_serv = d.siglaserv
            WHERE nullif(trim(d.caminhao), '') IS NOT NULL
            GROUP BY a.sigla, trim(d.caminhao)
        ), frota AS (
            SELECT sigla, min(chegada) AS primeira, sum(volume)::bigint AS volume_total,
                   json_agg(json_build_array(numero, volume::text, to_char(chegada,'DD/MM/YYYY'),
                       to_char(saida,'DD/MM/YYYY'), to_char(entrega,'DD/MM/YYYY'), transportador)
                       ORDER BY length(numero), numero)::text AS caminhoes
            FROM cargas GROUP BY sigla
        )
        SELECT b.sigla, c.nome, c.cidade, c.est, r.contato, r.email,
               f.primeira AS mindedata_inicio_desmontagem,
               coalesce(b.somadevolume_carga_desmontagem, f.volume_total) AS somadevolume_carga_desmontagem,
               f.caminhoes
        FROM operacional.qrybasemaladesmontagem_be b
        JOIN frota f ON f.sigla=b.sigla
        JOIN comercial.clientes c ON c.sigla=b.sigla
        LEFT JOIN (SELECT DISTINCT sigla, contato, email FROM operacional.qryrespdec) r ON r.sigla=b.sigla
        WHERE b.transporte='CLIENTE'
          AND b.mindedata_inicio_desmontagem >= @inicio
          AND b.mindedata_inicio_desmontagem < @fimExclusivo
        ORDER BY b.mindedata_inicio_desmontagem, b.sigla, r.contato
        """;

    internal sealed record Resultado(string Carta, string Planilha, int Registros);

    public static async Task<Resultado?> GerarAsync(
        DateTime inicio,
        DateTime fim,
        CancellationToken cancellationToken)
    {
        if (inicio.Date > fim.Date || fim.Date == DateTime.MaxValue.Date)
            throw new ArgumentException("Periodo invalido.");

        var settings = DataBaseSettings.Instance;
        var modelo = SistemaPathResolver.GetModeloPath("MODELO_CARTA_TRANSPORTE_DESMONTAGEM.docx");
        using var dados = new DataTable(MalaDiretaMontagem.NomePlanilha);

        await using (var connection = new NpgsqlConnection(settings.ConnectionString))
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand(Consulta, connection)
            {
                CommandTimeout = 120
            };
            command.Parameters.AddWithValue("inicio", NpgsqlDbType.Date, DateOnly.FromDateTime(inicio));
            command.Parameters.AddWithValue("fimExclusivo", NpgsqlDbType.Date, DateOnly.FromDateTime(fim).AddDays(1));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            for (var i = 0; i < reader.FieldCount; i++)
                dados.Columns.Add(reader.GetName(i), reader.GetFieldType(i));
            while (await reader.ReadAsync(cancellationToken))
            {
                var values = new object[reader.FieldCount];
                reader.GetValues(values);
                dados.Rows.Add(values);
            }
        }

        if (dados.Rows.Count == 0)
            return null;

        cancellationToken.ThrowIfCancellationRequested();
        var pasta = SistemaPathResolver.GetImpressosPath(
            $"CartaTransporteDesmontagem_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(pasta);
        var carta = Path.Combine(pasta, Path.GetFileName(modelo));
        var planilha = Path.Combine(pasta, "MALA_TRANSPORTE_DESMONTAGEM.xlsx");
        var assunto = $"TRANSPORTE PARA A DESMONTAGEM DECORAÇÃO DE NATAL {settings.Database}";

        try
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                MalaDiretaMontagem.ExportarExcel(dados, planilha, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                File.Copy(modelo, carta);
                MalaDiretaMontagem.VincularPlanilha(carta, planilha);
                MalaDiretaMontagem.ConfigurarAssuntoEmail(carta, assunto);
            }, cancellationToken);
        }
        catch
        {
            foreach (var path in new[] { carta, planilha })
                try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            try { Directory.Delete(pasta); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }

        return new Resultado(carta, planilha, dados.Rows.Count);
    }
}
