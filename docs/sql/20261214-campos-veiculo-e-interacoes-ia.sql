-- Sprint 08: novos campos de Veiculos + tabela InteracoesIA.
-- Equivalente a migration 20261214000100_AdicionarCamposVeiculoEInteracoesIA.
-- Uso: banco publicado (MonsterASP, Import SQL / Run T-SQL) quando nao for
-- possivel rodar Update-Database. Idempotente: pode rodar mais de uma vez.

IF COL_LENGTH('Veiculos', 'Categoria') IS NULL
    ALTER TABLE [Veiculos] ADD [Categoria] nvarchar(30) NOT NULL DEFAULT N'Economico';
IF COL_LENGTH('Veiculos', 'Lugares') IS NULL
    ALTER TABLE [Veiculos] ADD [Lugares] int NOT NULL DEFAULT 5;
IF COL_LENGTH('Veiculos', 'Cambio') IS NULL
    ALTER TABLE [Veiculos] ADD [Cambio] nvarchar(20) NOT NULL DEFAULT N'Manual';
IF COL_LENGTH('Veiculos', 'ValorDiaria') IS NULL
    ALTER TABLE [Veiculos] ADD [ValorDiaria] decimal(10,2) NOT NULL DEFAULT 0;
IF COL_LENGTH('Veiculos', 'ConsumoKmLitro') IS NULL
    ALTER TABLE [Veiculos] ADD [ConsumoKmLitro] decimal(5,2) NOT NULL DEFAULT 0;

IF OBJECT_ID(N'[InteracoesIA]') IS NULL
BEGIN
    CREATE TABLE [InteracoesIA] (
        [Id] int NOT NULL IDENTITY,
        [UsuarioId] int NOT NULL,
        [Tipo] nvarchar(30) NOT NULL,
        [Pergunta] nvarchar(1000) NOT NULL,
        [Resposta] nvarchar(4000) NOT NULL,
        [Fontes] nvarchar(2000) NOT NULL DEFAULT N'',
        [Modelo] nvarchar(100) NOT NULL DEFAULT N'',
        [DuracaoMs] bigint NOT NULL,
        [TokensEntrada] int NULL,
        [TokensSaida] int NULL,
        [CriadoEm] datetime2 NOT NULL,
        CONSTRAINT [PK_InteracoesIA] PRIMARY KEY ([Id])
    );
    CREATE INDEX [IX_InteracoesIA_CriadoEm] ON [InteracoesIA] ([CriadoEm]);
    CREATE INDEX [IX_InteracoesIA_UsuarioId] ON [InteracoesIA] ([UsuarioId]);
END;

IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory]
                   WHERE [MigrationId] = N'20261214000100_AdicionarCamposVeiculoEInteracoesIA')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214000100_AdicionarCamposVeiculoEInteracoesIA', N'8.0.15');

SELECT (SELECT COUNT(*) FROM [Veiculos]) AS Veiculos,
       (SELECT COUNT(*) FROM [InteracoesIA]) AS InteracoesIA;
