-- Datas previstas por sigla, considerando todos os caminhões.
CREATE OR REPLACE VIEW operacional.qrybasemaladesmontagem AS
WITH transportadores AS (
    SELECT a.sigla,
           min(d.data_chegada_shopping) AS primeira_chegada_shopping,
           string_agg(DISTINCT nullif(trim(d.transportadora), ''), ' / ' ORDER BY nullif(trim(d.transportadora), '')) FILTER (WHERE d.caminhao = '01') AS transportadorc1,
           string_agg(DISTINCT nullif(trim(d.transportadora), ''), ' / ' ORDER BY nullif(trim(d.transportadora), '')) FILTER (WHERE d.caminhao = '02') AS transportadorc2,
           string_agg(DISTINCT nullif(trim(d.transportadora), ''), ' / ' ORDER BY nullif(trim(d.transportadora), '')) FILTER (WHERE d.caminhao = '03') AS transportadorc3,
           string_agg(DISTINCT nullif(trim(d.transportadora), ''), ' / ' ORDER BY nullif(trim(d.transportadora), '')) FILTER (WHERE d.caminhao = '04') AS transportadorc4,
           string_agg(DISTINCT nullif(trim(d.transportadora), ''), ' / ' ORDER BY nullif(trim(d.transportadora), '')) FILTER (WHERE d.caminhao = '05') AS transportadorc5,
           string_agg(DISTINCT nullif(trim(d.transportadora), ''), ' / ' ORDER BY nullif(trim(d.transportadora), '')) FILTER (WHERE d.caminhao = '06') AS transportadorc6,
           string_agg(DISTINCT nullif(trim(d.transportadora), ''), ' / ' ORDER BY nullif(trim(d.transportadora), '')) FILTER (WHERE d.caminhao = '07') AS transportadorc7,
           string_agg(DISTINCT nullif(trim(d.transportadora), ''), ' / ' ORDER BY nullif(trim(d.transportadora), '')) FILTER (WHERE d.caminhao = '08') AS transportadorc8,
           string_agg(DISTINCT nullif(trim(d.transportadora), ''), ' / ' ORDER BY nullif(trim(d.transportadora), '')) FILTER (WHERE d.caminhao = '09') AS transportadorc9,
           string_agg(DISTINCT nullif(trim(d.transportadora), ''), ' / ' ORDER BY nullif(trim(d.transportadora), '')) FILTER (WHERE d.caminhao = '10') AS transportadorc10
    FROM operacional.t_cargas_desmontagem d
    JOIN producao.t_aprovados a ON a.sigla_serv = d.siglaserv
    GROUP BY a.sigla
)
SELECT b.sigla, b.grupo, b.regiao, b.transporte,
       b.mindedata_inicio_desmontagem, b.maxdedata_final_desmontagem,
       b.maxdedata_libera_area_desmontagem, b.somadevolume_carga_desmontagem,
       c.nome, coalesce(nullif(trim(c.nome_fantasia), ''), c.nome) AS nome_fantasia,
       c.cidade, c.est, c.ddd, c.fone1, c.fone2, c.fax, r.contato, r.email,
       t.primeira_chegada_shopping AS primeira_data_descarregamento, t.primeira_chegada_shopping,
       v1.c1, v1.m3c1 AS m3c1, v1.datac1, v1.datasaidac1, v1.datachegadacipoc1, t.transportadorc1,
       v2.c2, v2.m3c2 AS m3c2, v2.datac2, v2.datasaidac2, v2.datachegadacipoc2, t.transportadorc2,
       v3.c3, v3.m3c3 AS m3c3, v3.datac3, v3.datasaidac3, v3.datachegadacipoc3, t.transportadorc3,
       v4.c4, v4.m4c4 AS m3c4, v4.datac4, v4.datasaidac4, v4.datachegadacipoc4, t.transportadorc4,
       v5.c5, v5.m5c5 AS m3c5, v5.datac5, v5.datasaidac5, v5.datachegadacipoc5, t.transportadorc5,
       v6.c6, v6.m6c6 AS m3c6, v6.datac6, v6.datasaidac6, v6.datachegadacipoc6, t.transportadorc6,
       v7.c7, v7.m7c7 AS m3c7, v7.datac7, v7.datasaidac7, v7.datachegadacipoc7, t.transportadorc7,
       v8.c8, v8.m8c8 AS m3c8, v8.datac8, v8.datasaidac8, v8.datachegadacipoc8, t.transportadorc8,
       v9.c9, v9.m9c9 AS m3c9, v9.datac9, v9.datasaidac9, v9.datachegadacipoc9, t.transportadorc9,
       v10.c10, v10.m10c10 AS m3c10, v10.datac10, v10.datasaidac10, v10.datachegadacipoc10, t.transportadorc10
FROM operacional.qrybasemaladesmontagem_be b
JOIN comercial.clientes c ON c.sigla = b.sigla
LEFT JOIN (SELECT DISTINCT sigla, contato, email FROM operacional.qryrespdec) r ON r.sigla = b.sigla
LEFT JOIN transportadores t ON t.sigla = b.sigla
LEFT JOIN operacional.caminao_desmontagem_c1 v1 ON v1.sigla = b.sigla
LEFT JOIN operacional.caminao_desmontagem_c2 v2 ON v2.sigla = b.sigla
LEFT JOIN operacional.caminao_desmontagem_c3 v3 ON v3.sigla = b.sigla
LEFT JOIN operacional.caminao_desmontagem_c4 v4 ON v4.sigla = b.sigla
LEFT JOIN operacional.caminao_desmontagem_c5 v5 ON v5.sigla = b.sigla
LEFT JOIN operacional.caminao_desmontagem_c6 v6 ON v6.sigla = b.sigla
LEFT JOIN operacional.caminao_desmontagem_c7 v7 ON v7.sigla = b.sigla
LEFT JOIN operacional.caminao_desmontagem_c8 v8 ON v8.sigla = b.sigla
LEFT JOIN operacional.caminao_desmontagem_c9 v9 ON v9.sigla = b.sigla
LEFT JOIN operacional.caminao_desmontagem_c10 v10 ON v10.sigla = b.sigla;

-- Consulta para a carta de transporte por conta do cliente:
-- SELECT * FROM operacional.qrybasemaladesmontagem
-- WHERE transporte = 'CLIENTE'
-- ORDER BY primeira_data_descarregamento NULLS LAST, sigla, contato;
