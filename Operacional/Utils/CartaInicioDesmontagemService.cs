using Npgsql;
using NpgsqlTypes;
using Operacional.DataBase;
using System.Data;
using System.IO;

namespace Operacional.Utils;

internal static class CartaInicioDesmontagemService
{
    private const string NomePlanilha = "qrybasemaladesmontagem";
    private const string Consulta = """
        SELECT a.sigla,
            (array_agg(d.obs_desmontagem ORDER BY d.data_inicio_desmontagem DESC NULLS LAST))[1] AS ultimoDeobs_desmontagem,
            (array_agg(concat(to_char(d.data_inicio_desmontagem, 'DD/MM/YYYY'), '-22:00:00 Horas') ORDER BY d.data_inicio_desmontagem ASC NULLS LAST))[1] AS inicio,
            (array_agg(d.data_inicio_desmontagem ORDER BY d.data_inicio_desmontagem ASC NULLS LAST))[1] AS primeiroDedata_inicio_desmontagem,
            (array_agg(concat(to_char(d.data_final_desmontagem, 'DD/MM/YYYY'), '-09:00:00 Horas') ORDER BY d.data_inicio_desmontagem DESC NULLS LAST))[1] AS fim,
            (array_agg(concat(to_char(d.data_libera_area_desmontagem, 'DD/MM/YYYY'), '-09:00:00 Horas') ORDER BY d.data_inicio_desmontagem DESC NULLS LAST))[1] AS libera,
            r.contato, r.email, c.nome, c.ddd, c.fone1, c.fone2, c.fax, c.cidade, c.est,
            coalesce(nullif(trim(c.nome_fantasia), ''), c.nome) AS nome_fantasia
        FROM operacional.t_data_efetiva AS d
        JOIN producao.t_aprovados AS a ON a.sigla_serv = d.siglaserv
        JOIN comercial.clientes AS c ON c.sigla = a.sigla
        LEFT JOIN operacional.qryrespdec AS r ON r.sigla = c.sigla
        GROUP BY a.sigla, r.contato, r.email, c.nome, c.ddd, c.fone1, c.fone2, c.fax, c.cidade, c.est, c.nome_fantasia
        HAVING min(d.data_inicio_desmontagem) >= @inicio
           AND min(d.data_inicio_desmontagem) < @fimExclusivo
        ORDER BY a.sigla, r.contato
        """;

    internal sealed record Resultado(string Carta, string Planilha, int Registros);

    public static async Task<Resultado?> GerarAsync(DateTime inicio, DateTime fim, CancellationToken cancellationToken)
    {
        var settings = DataBaseSettings.Instance;
        var modelo = SistemaPathResolver.GetModeloPath("MODELO_CARTA INICIO_DESMONTAGEM.docx");
        using var dados = new DataTable(NomePlanilha);

        await using (var connection = new NpgsqlConnection(settings.ConnectionString))
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand(Consulta, connection) { CommandTimeout = 120 };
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
            $"CartaInicioDesmontagem_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(pasta);
        var carta = Path.Combine(pasta, Path.GetFileName(modelo));
        var planilha = Path.Combine(pasta, "MALA_INICIO_DESMONTAGEM.xlsx");
        var assunto = $"INÍCIO DA DESMONTAGEM DECORAÇÃO DE NATAL {settings.Database}";

        try
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                MalaDiretaMontagem.ExportarExcel(dados, planilha, cancellationToken, NomePlanilha);
                cancellationToken.ThrowIfCancellationRequested();
                File.Copy(modelo, carta);
                MalaDiretaMontagem.VincularPlanilha(carta, planilha, NomePlanilha);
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
