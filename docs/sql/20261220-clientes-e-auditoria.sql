-- Sprint 08 (20/12/2026): tabela Clientes, auditoria de edicao e
-- dados de demonstracao. Rodar UMA vez no banco publicado (db87612),
-- pelo Run T-SQL do painel, ANTES do Pull latest + Build & publish
-- desta versao (o codigo novo consulta a tabela e as colunas novas).
-- O script e idempotente: rodar de novo nao duplica nada.

-- 1) Tabela Clientes (cadastro proprio; permite cliente sem locacao).
IF OBJECT_ID(N'[Clientes]', N'U') IS NULL
BEGIN
    CREATE TABLE [Clientes] (
        [Id] int NOT NULL IDENTITY(1,1),
        [Nome] nvarchar(100) NOT NULL,
        [Cpf] nvarchar(11) NOT NULL,
        [Email] nvarchar(100) NOT NULL DEFAULT N'',
        [EnderecoRua] nvarchar(max) NOT NULL DEFAULT N'',
        [EnderecoBairro] nvarchar(max) NOT NULL DEFAULT N'',
        [EnderecoCidade] nvarchar(max) NOT NULL DEFAULT N'',
        [EnderecoEstado] nvarchar(max) NOT NULL DEFAULT N'',
        [CriadoEm] datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
        [UltimoEditorId] int NULL,
        [UltimoEditorNome] nvarchar(100) NULL,
        [EditadoEm] datetime2 NULL,
        CONSTRAINT [PK_Clientes] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Clientes_Cpf] ON [Clientes] ([Cpf]);
END;

-- 2) Auditoria de edicao em Veiculos (quem editou por ultimo).
IF COL_LENGTH(N'Veiculos', N'UltimoEditorId') IS NULL
    ALTER TABLE [Veiculos] ADD [UltimoEditorId] int NULL;
IF COL_LENGTH(N'Veiculos', N'UltimoEditorNome') IS NULL
    ALTER TABLE [Veiculos] ADD [UltimoEditorNome] nvarchar(100) NULL;
IF COL_LENGTH(N'Veiculos', N'EditadoEm') IS NULL
    ALTER TABLE [Veiculos] ADD [EditadoEm] datetime2 NULL;

-- 3) Clientes de demonstracao que ainda nao locaram (CPFs validos,
-- gerados pela regra dos digitos verificadores).
IF NOT EXISTS (SELECT 1 FROM [Clientes] WHERE [Cpf] = N'91814684310')
    INSERT INTO [Clientes] ([Nome], [Cpf], [Email], [EnderecoRua], [EnderecoBairro],
        [EnderecoCidade], [EnderecoEstado], [UltimoEditorId], [UltimoEditorNome], [EditadoEm])
    SELECT N'Paula Mendes Ferreira', N'91814684310', N'paula.mendes@exemplo.com',
        N'Rua das Palmeiras, 210', N'Pituba', N'Salvador', N'BA',
        u.[Id], u.[Nome], DATEADD(DAY, -2, SYSUTCDATETIME())
    FROM (SELECT TOP 1 [Id], [Nome] FROM [Usuarios]
          WHERE [Perfil] = N'Funcionario' ORDER BY [Nome]) AS u;

IF NOT EXISTS (SELECT 1 FROM [Clientes] WHERE [Cpf] = N'95909280481')
    INSERT INTO [Clientes] ([Nome], [Cpf], [Email], [EnderecoRua], [EnderecoBairro],
        [EnderecoCidade], [EnderecoEstado], [UltimoEditorId], [UltimoEditorNome], [EditadoEm])
    SELECT N'Rodrigo Alves Pinto', N'95909280481', N'rodrigo.alves@exemplo.com',
        N'Avenida Oceanica, 845', N'Barra', N'Salvador', N'BA',
        u.[Id], u.[Nome], DATEADD(DAY, -1, SYSUTCDATETIME())
    FROM (SELECT TOP 1 [Id], [Nome] FROM [Usuarios]
          WHERE [Perfil] = N'Funcionario' ORDER BY [Nome] DESC) AS u;

-- 4) Demonstracao da auditoria: veiculos editados por usuarios
-- diferentes (um funcionario por veiculo, em rodizio), so nos que
-- ainda nao tem autor registrado.
WITH funcionarios AS (
    SELECT [Id], [Nome],
           ROW_NUMBER() OVER (ORDER BY [Nome]) AS rn,
           COUNT(*) OVER () AS total
    FROM [Usuarios] WHERE [Perfil] = N'Funcionario'
),
veiculos AS (
    SELECT [Id], ROW_NUMBER() OVER (ORDER BY [Id]) AS rn
    FROM [Veiculos] WHERE [UltimoEditorNome] IS NULL
)
UPDATE v
SET v.[UltimoEditorId] = f.[Id],
    v.[UltimoEditorNome] = f.[Nome],
    v.[EditadoEm] = DATEADD(HOUR, -v2.rn * 7, SYSUTCDATETIME())
FROM [Veiculos] v
JOIN veiculos v2 ON v2.[Id] = v.[Id]
JOIN funcionarios f ON f.rn = ((v2.rn - 1) % f.total) + 1;

-- Conferencia.
SELECT [Nome], [Cpf], [UltimoEditorNome], [EditadoEm] FROM [Clientes] ORDER BY [Nome];
SELECT [Placa], [Marca], [Modelo], [UltimoEditorNome], [EditadoEm]
FROM [Veiculos] ORDER BY [Id];
