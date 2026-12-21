-- Sprint 08 (21/12/2026): tipo de motorizacao do veiculo, PARTE 2.
-- Rodar DEPOIS da parte 1, no mesmo Run T-SQL, e ANTES do
-- Pull latest + Build & publish. Classifica a frota de demonstracao
-- de forma plausivel (mistura de combustao, hibrido e eletrico).
-- So classifica na primeira vez: se ja houver algum hibrido ou
-- eletrico, nao mexe em nada, para nao desfazer edicao manual.

IF NOT EXISTS (SELECT 1 FROM [Veiculos]
               WHERE [Motorizacao] IN (N'Hibrido', N'Eletrico'))
BEGIN
    UPDATE [Veiculos] SET [Motorizacao] = N'Hibrido'
    WHERE [Modelo] LIKE N'%Corolla Cross%'
       OR [Modelo] LIKE N'%Kicks%'
       OR [Modelo] LIKE N'%Tracker%';

    UPDATE [Veiculos] SET [Motorizacao] = N'Eletrico'
    WHERE [Modelo] LIKE N'%Polo%'
       OR [Modelo] LIKE N'%Onix%';
END;

-- Conferencia: frota com o tipo de motorizacao de cada veiculo.
SELECT [Placa], [Marca], [Modelo], [Ano], [Motorizacao], [Status]
FROM [Veiculos]
ORDER BY [Id];

SELECT [Motorizacao], COUNT(*) AS Veiculos
FROM [Veiculos]
GROUP BY [Motorizacao]
ORDER BY [Motorizacao];
