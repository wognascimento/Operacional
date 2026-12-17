using CommunityToolkit.Mvvm.ComponentModel;
using Dapper;
using Npgsql;
using Operacional.DataBase;
using Operacional.DataBase.Models;
using Operacional.DataBase.Models.DTOs;
using System.Collections.ObjectModel;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Operacional.Views.Transporte;

/// <summary>
/// Interação lógica para TransporteDesmontagem.xam
/// </summary>
public partial class TransporteDesmontagem : UserControl
{
    private readonly DataBaseSettings BaseSettings = DataBaseSettings.Instance;

    public TransporteDesmontagem()
    {
        InitializeComponent();
        this.DataContext = new TransporteDesmontagemViewModel();
        Loaded += TransporteDesmontagem_Loaded;
        PreviewKeyDown += AtualizarPorTecla;
    }

    private bool carregado;
    private bool atualizando;

    private async void AtualizarPorTecla(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F5) return;
        e.Handled = true;
        if (e.IsRepeat || atualizando || !GridManualRefresh.PodeAtualizar(radGridView)) return;
        await AtualizarAsync();
    }

    private async void TransporteDesmontagem_Loaded(object sender, RoutedEventArgs e)
    {
        if (!carregado) await AtualizarAsync();
    }

    private async Task AtualizarAsync()
    {
        if (atualizando) return;
        atualizando = true;
        try
        {
            if (DataContext is TransporteDesmontagemViewModel vm)
            {
                await GridManualRefresh.AtualizarAsync(radGridView, async () =>
                {
                    await vm.GetTransportadorasAsync();
                    await vm.GetTransportesAsync();
                });
                carregado = true;
            }
        }
        catch (PostgresException ex)
        {
            MessageBox.Show(ex.Message, "Erro ao salvar dados", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Erro inesperado: " + ex.Message, "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { atualizando = false; }
    }

    private void RadGridView_RowValidating(object sender, Telerik.Windows.Controls.GridViewRowValidatingEventArgs e)
    {
        if (e.Row?.IsInEditMode != true) return;
        if (e.Row.Item is not TranspDesmontDTO item) return;
        if (item.num_caminhoes_desmont is null or < 0) { e.IsValid = false; return; }
        var vm = (TransporteDesmontagemViewModel)DataContext;
        ValidatedGridSave.Save(sender, e, async () =>
        {
            var anteriores = item.Cargas.OrderBy(c => c.id).Select(c => (c.id, c.caminhao)).ToArray();
            int quantidade = item.num_caminhoes_desmont.Value;
            if (quantidade < anteriores.Length)
            {
                var excluir = anteriores.OrderByDescending(c => int.Parse(c.caminhao!))
                    .Take(anteriores.Length - quantidade).Select(c => c.caminhao);
                if (MessageBox.Show(Window.GetWindow(this),
                    $"Reduzir de {anteriores.Length} para {quantidade} caminhões de {item.siglaserv}?\n\n" +
                    $"Caminhões: {string.Join(", ", excluir)}.\nAs cargas e seus romaneios de desmontagem serão excluídos mesmo com dados preenchidos ou movimentações.\n\nConfirmar a exclusão definitiva?",
                    "Confirmar redução", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    throw new InvalidOperationException("Redução cancelada. Pressione ESC para restaurar a quantidade.");
            }
            var transporte = new OperacionalTranporteDesmontagemModel
            {
                versao = item.versao,
                siglaserv = item.siglaserv,
                prazo_chegada = Convert.ToInt16(item.prazo_chegada),
                volume_carga_desmontagem = Convert.ToInt16(item.volume_carga_desmontagem),
                num_caminhoes_desmont = Convert.ToInt16(quantidade),
                transportadora = item.transportadora
            };
            await vm.AtualizarTransporteAsync(transporte, item.data_inicio_desmontagem, anteriores);
            item.versao = transporte.versao;
        }, async () =>
        {
            item.Cargas = await vm.CaminhoesSigla(item.siglaserv);
            radGridView.Rebind();
        });
    }

    private void RadGridViewFilho_RowValidating(object sender, Telerik.Windows.Controls.GridViewRowValidatingEventArgs e)
    {
        if (e.Row?.IsInEditMode != true) return;
        if (e.Row.Item is not OperacionalCargaDesmontagemModel c) return;
        ValidatedGridSave.Save(sender, e, async () =>
        {
                var carga = new t_cargas_desmontagem
                {
                    id = c.id,
                    versao = c.versao,
                    siglaserv = c.siglaserv,
                    data_chegada_shopping = c.data_chegada_shopping,
                    data_saida_shopping = c.data_saida_shopping,
                    volume = c.volume,
                    caminhao = c.caminhao,
                    prev_volume = c.prev_volume,
                    data_chegada_cipolatti = c.data_chegada_cipolatti,
                    obs = c.obs,
                    transportadora = c.transportadora,
                    confirmado = c.confirmado,
                    descarga_caminhao = c.descarga_caminhao,
                    obs_recebimento = c.obs_recebimento,
                    vl_est_frete = c.vl_est_frete,
                    vl_est_seguro = c.vl_est_seguro,
                    vl_est_icms = c.vl_est_icms,
                    vl_est_total = c.vl_est_total,
                    obs_embalagem = c.obs_embalagem,
                    data_chegada_galpao = c.data_chegada_galpao,
                    hora_chegada_galpao = c.hora_chegada_galpao,
                    placa_caminhao = c.placa_caminhao,
                    obs_frete_caminhao_desmont = c.obs_frete_caminhao_desmont
                };

            await ((TransporteDesmontagemViewModel)DataContext).UpsertcargaDesmontagem(carga);
            c.id = checked((int)carga.id);
            c.versao = carga.versao;
        });
    }
}

public partial class TransporteDesmontagemViewModel : ObservableObject
{
    private readonly DataBaseSettings BaseSettings = DataBaseSettings.Instance;

    [ObservableProperty]
    private ObservableCollection<TranportadoraModel> transportadoras;

    [ObservableProperty]
    private ObservableCollection<TranspDesmontDTO> transportes;

    public async Task GetTransportadorasAsync()
    {
        using var conn = new NpgsqlConnection(BaseSettings.ConnectionString);
        var sql = @"SELECT * FROM operacional.tbltranportadoras ORDER BY nometransportadora";
        var lista = (await conn.QueryAsync<TranportadoraModel>(sql)).ToList();
        Transportadoras = new ObservableCollection<TranportadoraModel>(lista);
    }

    // método convertido para Dapper
    public async Task GetTransportesAsync()
    {

        var sqlTransporte = @"
            SELECT
                v.*, t.xmin::text AS versao
            FROM operacional.qryfrmtranspdesmont v
            LEFT JOIN operacional.t_tranportes_desmont t ON t.siglaserv = v.siglaserv;";

        var sqlCargas = @"
            SELECT
                *, xmin::text AS versao
            FROM operacional.t_cargas_desmontagem;"; // ajuste schema/nome se necessário

        using var conn = new NpgsqlConnection(BaseSettings.ConnectionString);
        await conn.OpenAsync();

        // busca ambas as listas em paralelo
        var transTask = await conn.QueryAsync<TranspDesmontDTO>(sqlTransporte);
        var cargasTask = await conn.QueryAsync<OperacionalCargaDesmontagemModel>(sqlCargas);

        var qryList = (transTask).ToList();
        var cargasList = (cargasTask).ToList();

        // Função local para mapear cargas (mantém a lógica de ordenação e projeção)
        ObservableCollection<OperacionalCargaDesmontagemModel> MapearCargas(string siglaServ)
        {
            var cargasParaSigla = cargasList
                .Where(c => string.Equals(c.siglaserv, siglaServ, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.caminhao)
                .Select(c => new OperacionalCargaDesmontagemModel
                {
                    versao = c.versao,
                    id = c.id,
                    siglaserv = c.siglaserv,
                    data_chegada_shopping = c.data_chegada_shopping,
                    data_saida_shopping = c.data_saida_shopping,
                    volume = c.volume,
                    caminhao = c.caminhao,
                    prev_volume = c.prev_volume,
                    data_chegada_cipolatti = c.data_chegada_cipolatti,
                    obs = c.obs,
                    transportadora = c.transportadora,
                    confirmado = c.confirmado,
                    descarga_caminhao = c.descarga_caminhao,
                    obs_recebimento = c.obs_recebimento,
                    vl_est_frete = c.vl_est_frete,
                    vl_est_seguro = c.vl_est_seguro,
                    vl_est_icms = c.vl_est_icms,
                    vl_est_total = c.vl_est_total,
                    obs_embalagem = c.obs_embalagem,
                    data_chegada_galpao = c.data_chegada_galpao,
                    hora_chegada_galpao = c.hora_chegada_galpao,
                    placa_caminhao = c.placa_caminhao,
                    obs_frete_caminhao_desmont = c.obs_frete_caminhao_desmont
                })
                .ToList();

            return new ObservableCollection<OperacionalCargaDesmontagemModel>(cargasParaSigla);
        }

        // Projeta a lista principal associando as cargas
        var resultado = new ObservableCollection<TranspDesmontDTO>(
            [.. qryList.Select(q => new TranspDesmontDTO
                {
                    versao = q.versao,
                    siglaserv = q.siglaserv,
                    transporte = q.transporte,
                    regiao = q.regiao,
                    cidade = q.cidade,
                    prazo_chegada = q.prazo_chegada,
                    volume_carga_desmontagem = q.volume_carga_desmontagem,
                    data_inicio_desmontagem = q.data_inicio_desmontagem,
                    data_final_desmontagem = q.data_final_desmontagem,
                    data_libera_area_desmontagem = q.data_libera_area_desmontagem,
                    num_caminhoes_desmont = q.num_caminhoes_desmont,
                    transportadora = q.transportadora,
                    ok = q.ok,
                    local_descarga = q.local_descarga,
                    comboio = q.comboio,
                    valor_frete_desmont = q.valor_frete_desmont,
                    cubagem_por_produto = q.cubagem_por_produto,
                    cubagem_expedida = q.cubagem_expedida,
                    perc_shop = q.perc_shop,
                    data_altera = q.data_altera,
                    alterado_por = q.alterado_por,
                    sigla_serv = q.sigla_serv,
                    Cargas = MapearCargas(q.siglaserv)
                })]
        );

        Transportes = resultado;

    }

    public async Task<bool> AtualizarTransporteAsync(OperacionalTranporteDesmontagemModel transporteAtualizado, DateTime? data, (int id, string? caminhao)[] anteriores)
    {
        using var conn = new NpgsqlConnection(BaseSettings.ConnectionString);

        // 1. Verifica se existe
        var sqlExiste = @"SELECT 1 FROM operacional.t_tranportes_desmont WHERE siglaserv = @siglaserv";
        var existe = await conn.ExecuteScalarAsync<int?>(sqlExiste, new { transporteAtualizado.siglaserv });

        if (existe == null)
            throw new InvalidOperationException("Transporte nao encontrado. Recarregue a tela.");

        // 2. Atualiza somente os campos enviados
        var sqlUpdate = @"
        UPDATE operacional.t_tranportes_desmont
            SET 
                prazo_chegada = @prazo_chegada,
                volume_carga_desmontagem = @volume_carga_desmontagem,
                num_caminhoes_desmont = @num_caminhoes_desmont,
                transportadora = @transportadora
            WHERE siglaserv = @siglaserv
        ";

        await conn.OpenAsync();
        await using var trans = await conn.BeginTransactionAsync();
        var anterior = await conn.QuerySingleAsync<OperacionalTranporteDesmontagemModel>(
            "SELECT *, xmin::text AS versao FROM operacional.t_tranportes_desmont WHERE siglaserv = @siglaserv FOR UPDATE;", transporteAtualizado, trans);
        if (string.IsNullOrEmpty(transporteAtualizado.versao) || anterior.versao != transporteAtualizado.versao)
            throw new InvalidOperationException("Este transporte foi alterado em outra tela ou estacao. Cancele a edicao e pressione F5.");
        if (await conn.ExecuteAsync(sqlUpdate, transporteAtualizado, trans) != 1)
            throw new InvalidOperationException("Transporte nao encontrado. Recarregue a tela.");
        await SincronizarCaminhoes(transporteAtualizado.siglaserv, transporteAtualizado.num_caminhoes_desmont,
            data, transporteAtualizado.transportadora, conn, trans, anterior.transportadora != transporteAtualizado.transportadora, anteriores);
        var versao = await conn.QuerySingleAsync<string>(
            "SELECT xmin::text FROM operacional.t_tranportes_desmont WHERE siglaserv=@siglaserv", transporteAtualizado, trans);
        await trans.CommitAsync();
        transporteAtualizado.versao = versao;
        return true;
    }
    public async Task SincronizarCaminhoes(
        string siglaServ,
        int? totalCaminhoes,
        DateTime? data,
        string transportadora, NpgsqlConnection conn, NpgsqlTransaction trans, bool atualizarTransportadora, (int id, string? caminhao)[] anteriores)
    {
        try
        {
            if (totalCaminhoes is null or < 0) throw new InvalidOperationException("Informe a quantidade de caminhoes.");

            // ============================================
            // 1. Buscar caminhões existentes
            // ============================================
            var sqlSelect = @"
                SELECT * 
                FROM operacional.t_cargas_desmontagem 
                WHERE siglaserv = @siglaServ 
                ORDER BY caminhao FOR UPDATE;
            ";

            var caminhoesExistentes = (await conn.QueryAsync<OperacionalCargaDesmontagemModel>(
                sqlSelect, new { siglaServ }, trans)).ToList();

            int atuais = caminhoesExistentes.Count;
            if (!caminhoesExistentes.OrderBy(c => c.id).Select(c => (c.id, c.caminhao)).SequenceEqual(anteriores))
                throw new InvalidOperationException("As cargas mudaram desde a abertura. Cancele a edicao e pressione F5.");
            if (atuais > totalCaminhoes)
            {
                await ReducaoCargasDesmontagem.RemoverAsync(conn, trans, siglaServ, caminhoesExistentes, totalCaminhoes.Value);
                atuais = caminhoesExistentes.Count;
            }
            var numeros = caminhoesExistentes.Select(c => int.TryParse(c.caminhao, out var n) ? n : 0).ToHashSet();
            int proximoNumero = 1;

            // ============================================
            // 2. Atualizar os caminhões existentes
            // ============================================
            foreach (var cam in caminhoesExistentes)
            {
                bool precisaUpdate =
                    atualizarTransportadora && cam.transportadora != transportadora;

                if (precisaUpdate)
                {
                    var sqlUpdate = @"
                        UPDATE operacional.t_cargas_desmontagem
                        SET 
                            transportadora = @transportadora
                        WHERE id = @id
                        RETURNING *;
                    ";

                    var updated = await conn.QuerySingleAsync<OperacionalCargaDesmontagemModel>(
                        sqlUpdate,
                        new
                        {
                            id = cam.id,
                            transportadora,
                            data
                        },
                        trans
                    );

                    // Chamar sincronização de UPDATE
                    await SyncCargaParaRomaneio(conn, trans, updated, data);
                }
                else
                    await SyncCargaParaRomaneio(conn, trans, cam, data);
            }

            // ============================================
            // 3. Adicionar caminhões faltantes
            // ============================================
            if (atuais < totalCaminhoes)
            {
                for (int i = atuais + 1; i <= totalCaminhoes; i++)
                {
                    while (numeros.Contains(proximoNumero)) proximoNumero++;
                    numeros.Add(proximoNumero);
                    var novo = new OperacionalCargaDesmontagemModel
                    {
                        siglaserv = siglaServ,
                        caminhao = proximoNumero.ToString().PadLeft(2, '0'),
                        data_chegada_shopping = data?.AddDays(i - 1),
                        transportadora = transportadora,
                        placa_caminhao = null
                    };

                    var sqlInsert = @"
                        INSERT INTO operacional.t_cargas_desmontagem
                            (siglaserv, caminhao, data_chegada_shopping, transportadora, placa_caminhao)
                        VALUES 
                            (@siglaserv, @caminhao, @data_chegada_shopping, @transportadora, @placa_caminhao)
                        RETURNING *;
                    ";

                    var inserted = await conn.QuerySingleAsync<OperacionalCargaDesmontagemModel>(
                        sqlInsert, novo, trans);

                    await SyncCargaParaRomaneio(conn, trans, inserted, data);
                }
            }

        }
        catch (Exception ex)
        {
            throw new Exception("Erro inesperado.", ex);
        }
    }

    private async Task SyncCargaParaRomaneio(
        IDbConnection conn,
        IDbTransaction trans,
        OperacionalCargaDesmontagemModel newRow, DateTime? inicioDesmontagem)
    {
        var dataRomaneio = DataRomaneioDesmontagem.Resolver(inicioDesmontagem, DateTime.Today);
        // 1. Buscar codtransportadora (corrigido)
        int? codTransportadora = null;

        if (!string.IsNullOrWhiteSpace(newRow.transportadora))
        {
            codTransportadora = await conn.ExecuteScalarAsync<int?>(@"
                SELECT codtransportadora
                FROM operacional.tbltranportadoras
                WHERE unaccent(lower(nometransportadora)) = unaccent(lower(@nome))
                LIMIT 1;
            ", new { nome = newRow.transportadora.Trim() }, trans);
        }

        int numeroCaminhao = int.Parse(newRow.caminhao);

        // 2. verificar se existe no romaneio
        bool existe = await conn.ExecuteScalarAsync<bool>(@"
            SELECT 1
            FROM expedicao.t_romaneio
            WHERE shopping_destino = @sigla
              AND numero_caminhao = @num
              AND operacao = 'DESCARREGAMENTO SHOPPING'
            LIMIT 1;
        ", new { sigla = newRow.siglaserv, num = numeroCaminhao }, trans);

        // 3. UPDATE se existe
        if (existe)
        {
            await conn.ExecuteAsync(@"
                UPDATE expedicao.t_romaneio
                SET 
                    codtransportadora = COALESCE(@codt, codtransportadora),
                    data_carregamento = @data
                WHERE shopping_destino = @sigla
                  AND numero_caminhao = @num
                  AND operacao = 'DESCARREGAMENTO SHOPPING';
            ",
                new
                {
                    data = dataRomaneio,
                    codt = codTransportadora, // se null, mantém a antiga
                    sigla = newRow.siglaserv,
                    num = numeroCaminhao
                }, trans);
        }
        else
        {
            // 4. INSERT se não existe
            await conn.ExecuteAsync(@"
                INSERT INTO expedicao.t_romaneio
                    (data_carregamento, codtransportadora, numero_caminhao, shopping_destino, operacao, local_carregamento)
                VALUES
                    (@data, @codt, @num, @sigla, 'DESCARREGAMENTO SHOPPING', 'JACAREÍ');
            ",
                new
                {
                    data = dataRomaneio,
                    codt = codTransportadora,
                    num = numeroCaminhao,
                    sigla = newRow.siglaserv
                }, trans);
        }
    }

    public async Task<ObservableCollection<OperacionalCargaDesmontagemModel>> CaminhoesSigla(string siglaServ)
    {
        using var conn = new NpgsqlConnection(BaseSettings.ConnectionString);
        var sql = @"SELECT *, xmin::text AS versao FROM operacional.t_cargas_desmontagem WHERE siglaserv = @siglaServ ORDER BY caminhao";
        var lista = (await conn.QueryAsync<OperacionalCargaDesmontagemModel>(sql, new { siglaServ })).ToList();
        return new ObservableCollection<OperacionalCargaDesmontagemModel>(lista);
    }

    public Task UpsertcargaDesmontagem(t_cargas_desmontagem model)
    {
        return CargaDesmontagemRepository.SalvarAsync(model, true);
    }
}
