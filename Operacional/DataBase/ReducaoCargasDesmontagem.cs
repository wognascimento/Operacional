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
        foreach (var carga in remover)
        {
            await conn.ExecuteAsync("""
                DELETE FROM expedicao.t_romaneio WHERE shopping_destino=@sigla
                    AND numero_caminhao=@numero AND operacao='DESCARREGAMENTO SHOPPING';
                """, new { sigla, numero = int.Parse(carga.caminhao!) }, tx);
            if (await conn.ExecuteAsync("""
                DELETE FROM operacional.t_cargas_desmontagem WHERE id=@id AND siglaserv=@sigla;
                """, new { sigla, carga.id }, tx) != 1)
                throw new InvalidOperationException($"Não foi possível excluir o caminhão {carga.caminhao} de {sigla}.");
            cargas.Remove(carga);
        }
    }
}
