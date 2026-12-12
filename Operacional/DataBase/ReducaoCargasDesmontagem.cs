using Dapper;
using Npgsql;
using Operacional.DataBase.Models;

namespace Operacional.DataBase;

internal static class ReducaoCargasDesmontagem
{
    internal static async Task RemoverAsync(NpgsqlConnection conn, NpgsqlTransaction tx,
        string sigla, List<OperacionalCargaDesmontagemModel> cargas, int quantidade)
    {
        if (cargas.Any(c => !int.TryParse(c.caminhao, out var n) || n <= 0) ||
            cargas.Select(c => int.Parse(c.caminhao!)).Distinct().Count() != cargas.Count)
            throw new InvalidOperationException("Numeracao dos caminhoes invalida ou duplicada. Revise as cargas antes de reduzir.");
        var remover = cargas.OrderByDescending(c => int.Parse(c.caminhao!)).Take(cargas.Count - quantidade).ToArray();
        // Impede novas movimentacoes entre a verificacao e a exclusao.
        await conn.ExecuteAsync("""
            LOCK TABLE expedicao.t_romaneio, expedicao.romaneio_foto_finalizacoes,
                expedicao.t_conf_carga_geral, expedicao.t_conf_carga_geral_coletor,
                expedicao.t_pre_conferencia, expedicao.t_envio_baia_galpoes,
                expedicao.t_envio_baia_galpoes_jac, expedicao.t_envio_baia_galpoes_tab,
                expedicao.tbl_controle_baia_enderecamento IN SHARE ROW EXCLUSIVE MODE
            """, transaction: tx, commandTimeout: 15);
        var bloqueios = new List<string>();
        foreach (var carga in remover)
        {
            var parametros = new { sigla, numero = int.Parse(carga.caminhao!), carga.id };
            bool usada = await conn.ExecuteScalarAsync<bool>("""
                SELECT EXISTS (
                    SELECT 1 FROM operacional.t_cargas_desmontagem c,
                    LATERAL jsonb_each(to_jsonb(c) - ARRAY['id','siglaserv','caminhao',
                        'data_chegada_shopping','transportadora','data_altera','alterado_por',
                        'inserido_por','inserido_em','cadastrado_por','cadastrado_em']) p
                    WHERE c.id=@id AND p.value NOT IN ('null'::jsonb,'""'::jsonb,'0'::jsonb,'false'::jsonb)
                ) OR EXISTS (
                    SELECT 1 FROM expedicao.t_romaneio r,
                    LATERAL jsonb_each(to_jsonb(r) - ARRAY['cod_romaneiro','data_carregamento',
                        'codtransportadora','numero_caminhao','shopping_destino','operacao',
                        'local_carregamento','incluido_por','incluido_data','alterado_por','alterado_data']) p
                    WHERE r.shopping_destino=@sigla AND r.numero_caminhao=@numero
                      AND r.operacao='DESCARREGAMENTO SHOPPING'
                      AND p.value NOT IN ('null'::jsonb,'""'::jsonb,'0'::jsonb,'false'::jsonb)
                ) OR EXISTS (
                    SELECT 1 FROM expedicao.romaneio_foto_finalizacoes f
                    JOIN expedicao.t_romaneio r ON r.cod_romaneiro=f.codigo_romaneio
                    WHERE r.shopping_destino=@sigla AND r.numero_caminhao=@numero
                      AND r.operacao='DESCARREGAMENTO SHOPPING'
                ) OR EXISTS (
                    SELECT 1 FROM (
                        SELECT shopp, caminhao::text FROM expedicao.t_conf_carga_geral
                        UNION ALL SELECT shopp, caminhao::text FROM expedicao.t_conf_carga_geral_coletor
                        UNION ALL SELECT shopp, caminhao::text FROM expedicao.t_pre_conferencia
                        UNION ALL SELECT shopp, caminhao::text FROM expedicao.t_envio_baia_galpoes
                        UNION ALL SELECT shopp, caminhao::text FROM expedicao.t_envio_baia_galpoes_jac
                        UNION ALL SELECT shopp, caminhao::text FROM expedicao.t_envio_baia_galpoes_tab
                        UNION ALL SELECT sigla_serv, baia_caminhao::text FROM expedicao.tbl_controle_baia_enderecamento
                    ) m WHERE upper(trim(shopp))=upper(trim(@sigla))
                        AND ltrim(trim(caminhao),'0')=@numero::text
                )
                """, parametros, tx);
            if (usada) bloqueios.Add(carga.caminhao!);
        }
        if (bloqueios.Count > 0)
            throw new InvalidOperationException($"Reducao bloqueada para {sigla}. Caminhoes com dados preenchidos, itens ou movimentacoes: {string.Join(", ", bloqueios)}. Nenhuma carga foi excluida.");
        foreach (var carga in remover)
        {
            await conn.ExecuteAsync("""
                DELETE FROM expedicao.t_romaneio WHERE shopping_destino=@sigla
                    AND numero_caminhao=@numero AND operacao='DESCARREGAMENTO SHOPPING';
                DELETE FROM operacional.t_cargas_desmontagem WHERE id=@id AND siglaserv=@sigla;
                """, new { sigla, numero = int.Parse(carga.caminhao!), carga.id }, tx);
            cargas.Remove(carga);
        }
    }
}
