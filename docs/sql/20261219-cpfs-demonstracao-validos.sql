-- Sprint 08 (19/12/2026): CPFs de demonstração válidos.
-- Os clientes/funcionários de demonstração foram inseridos via banco com
-- CPFs que não passam no verificador brasileiro (CpfHelper). Este script
-- troca esses CPFs por CPFs gerados que cumprem a regra dos dígitos
-- verificadores. O verificador NÃO foi afrouxado.
-- Rodar UMA vez no banco publicado (db87612), pelo import do painel.
-- A atribuição é determinística (ordem alfabética do nome), então rodar
-- de novo mantém os mesmos CPFs enquanto os nomes não mudarem.

-- Clientes (derivados das locações): um CPF válido por nome de cliente.
WITH clientes AS (
    SELECT NomeCliente,
           ROW_NUMBER() OVER (ORDER BY NomeCliente) AS rn
    FROM (SELECT DISTINCT NomeCliente FROM Locacoes) AS distintos
),
cpfs AS (
    SELECT * FROM (VALUES
        (1, '95988582940'),
        (2, '23572778905'),
        (3, '15826437413'),
        (4, '59137371053'),
        (5, '06913675828'),
        (6, '17149859895'),
        (7, '95702811038'),
        (8, '09106307477'),
        (9, '60692440798'),
        (10, '83611025402'),
        (11, '86395823949'),
        (12, '79594260238'),
        (13, '95917961700'),
        (14, '78535395253'),
        (15, '04388570893'),
        (16, '14672318940'),
        (17, '38791972884'),
        (18, '83348971624'),
        (19, '10393993981'),
        (20, '88742717787'),
        (21, '86235284330'),
        (22, '79424093764'),
        (23, '05566000371'),
        (24, '24425742923'),
        (25, '47866873089'),
        (26, '84214208013'),
        (27, '94255450498'),
        (28, '54146928664'),
        (29, '27289654471'),
        (30, '35401050003')
    ) AS v(rn, cpf)
)
UPDATE l
SET l.CpfCliente = c.cpf
FROM Locacoes l
JOIN clientes cl ON cl.NomeCliente = l.NomeCliente
JOIN cpfs c ON c.rn = cl.rn;

-- Funcionários de demonstração (Perfil = 1). O administrador não muda.
WITH funcionarios AS (
    SELECT Id, ROW_NUMBER() OVER (ORDER BY Nome) AS rn
    FROM Usuarios
    WHERE Perfil = 1
),
cpfs AS (
    SELECT * FROM (VALUES
        (1, '61255088893'),
        (2, '36265835467'),
        (3, '93794373740'),
        (4, '22047767008'),
        (5, '87370405028'),
        (6, '21735679267'),
        (7, '36758362310'),
        (8, '85374119656'),
        (9, '31209608103'),
        (10, '58950511894')
    ) AS v(rn, cpf)
)
UPDATE u
SET u.Cpf = c.cpf
FROM Usuarios u
JOIN funcionarios f ON f.Id = u.Id
JOIN cpfs c ON c.rn = f.rn;

-- Conferência: clientes e funcionários com os novos CPFs.
SELECT DISTINCT NomeCliente, CpfCliente FROM Locacoes ORDER BY NomeCliente;
SELECT Nome, Cpf, Perfil FROM Usuarios ORDER BY Nome;
