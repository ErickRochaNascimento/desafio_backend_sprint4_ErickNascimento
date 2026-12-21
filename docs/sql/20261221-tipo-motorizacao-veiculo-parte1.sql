-- Sprint 08 (21/12/2026): tipo de motorizacao do veiculo, PARTE 1.
-- Rodar no banco publicado (db87612), pelo Run T-SQL do painel,
-- ANTES da parte 2 e ANTES do Pull latest + Build & publish desta
-- versao (o codigo novo consulta a coluna nova).
-- Idempotente: rodar de novo nao duplica nem apaga nada.
-- A coluna nasce com Combustao para todos os veiculos existentes;
-- a classificacao da frota de demonstracao fica na parte 2.

IF COL_LENGTH(N'Veiculos', N'Motorizacao') IS NULL
    ALTER TABLE [Veiculos]
        ADD [Motorizacao] nvarchar(20) NOT NULL
            CONSTRAINT [DF_Veiculos_Motorizacao] DEFAULT N'Combustao';

-- Conferencia da parte 1: a coluna existe e quantos veiculos ha.
SELECT COUNT(*) AS Veiculos FROM [Veiculos];
