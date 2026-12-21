# SGL — Sistema de Gerenciamento de Locadora

Aplicação web completa para gerenciamento de uma locadora de veículos, com API REST em ASP.NET Core 8, banco de dados SQL Server e interface web responsiva servidos pelo mesmo servidor.

> **Contexto:** Ford Enter — Desafio Backend Sprint 4 (Implantação e Documentação de Sistemas), evoluído no Desafio Sprint 08 com recursos de IA (Google Gemini)

## Sobre

O SGL (Sistema de Gestão de Locação) permite o controle de veículos (frota), locações, clientes e funcionários, com autenticação JWT e dois níveis de acesso: **Administrador** e **Funcionário**.

## Funcionalidades

- Cadastro, busca, atualização e exclusão de veículos, com controle de status (disponível, alugado, em manutenção)
- Criação, conclusão e cancelamento de locações, com validação de CPF e de disponibilidade do veículo
- Consulta e atualização de dados de clientes a partir das locações
- Gerenciamento de usuários e funcionários, restrito ao administrador
- Dashboard com totais da frota e atividades do dia (locações, devoluções e cancelamentos)
- Assistente interno com IA (RAG sobre os dados reais da frota e das locações, com fontes)
- Recomendação de veículo por lugares, câmbio, motorização (híbrido, elétrico ou combustão), categoria, uso e orçamento da diária
- Registro de auditoria das interações de IA na tabela `InteracoesIA`
- Autenticação JWT com hash seguro de senhas (BCrypt)
- Documentação interativa da API com Swagger

## Tecnologias

- C# (.NET 8)
- ASP.NET Core 8 Web API
- SQL Server / SQL Server LocalDB
- Entity Framework Core 8.0.15 com Migrations
- JWT Bearer Authentication + BCrypt.Net-Next (hash de senhas)
- Swagger / Swashbuckle.AspNetCore 6.9.0
- HTML5 + Bootstrap 5.3 + JavaScript (Fetch API)
- Google Gemini API (ferramentas do Google, modelo `gemini-3.5-flash-lite`)
- Git / GitHub

| Pacote NuGet | Versão | Finalidade |
|---|---|---|
| BCrypt.Net-Next | 4.0.3 | Hash seguro de senhas |
| Microsoft.AspNetCore.Authentication.JwtBearer | 8.0.15 | Autenticação JWT |
| Microsoft.EntityFrameworkCore.SqlServer | 8.0.15 | Integração com SQL Server |
| Microsoft.EntityFrameworkCore.Tools | 8.0.15 | Migrations e CLI |
| Swashbuckle.AspNetCore | 6.9.0 | Documentação Swagger |

## Pré-requisitos

- .NET 8 SDK
- SQL Server LocalDB

## Como rodar

1. Clone o repositório:

```bash
git clone https://github.com/ErickRochaNascimento/desafio_backend_sprint4_ErickNascimento.git
```

2. Acesse a pasta do projeto:

```bash
cd desafio_backend_sprint4_ErickNascimento/LocadoraAPI
```

3. Verifique a string de conexão em `appsettings.json` (LocalDB já está configurado por padrão):

```json
"DefaultConnection": "Server=(localdb)\\mssqllocaldb;Database=LocadoraDB;Trusted_Connection=True;TrustServerCertificate=True;"
```

4. Execute as migrations para criar o banco de dados:

```bash
dotnet ef database update
```

5. Inicie a aplicação:

```bash
dotnet run
```

6. Acesse no navegador:
   - **Frontend:** `http://localhost:5078`
   - **Swagger:** `http://localhost:5078/swagger`

**Credenciais do administrador padrão (criado automaticamente pelo seed):**

| Campo | Valor |
|---|---|
| E-mail | `admin@locadora.com` |
| Senha | `Admin@123` |

## Inteligência Artificial (Sprint 08)

Todo o código de IA fica na pasta `LocadoraAPI/IA/`: controller, serviço,
provedor Google Gemini, montagem de contexto a partir do banco, pontuação
da recomendação, DTOs e o modelo de log `InteracaoIA`.

Recursos:

1. **Assistente interno com RAG** — chat em popup na lateral direita
   (ícone no canto inferior direito, em todas as telas) que responde em
   linguagem natural a partir dos dados reais (clientes, veículos,
   locações, devoluções de hoje, vencidas), citando as fontes, com
   contexto das últimas 10 perguntas guardado na sessão. Quem busca o
   fato é o código; o modelo apenas redige. Pelo chat também dá para
   cadastrar um veículo: coleta guiada, resumo e confirmação na tela
   antes de gravar.
2. **Recomendação de veículo** — filtro e pontuação determinísticos em
   código (nota de 0 a 100; lugares, câmbio, motorização, categoria, uso, diária e
   consumo), só com veículos disponíveis; se nenhum atender a todos os
   critérios, mostra os mais próximos. O modelo apenas justifica o
   top 3. O botão "Usar este veículo" abre a nova locação com o
   veículo pré-selecionado.

Governança: a IA nunca cria, conclui ou cancela locação sozinha; CPF,
e-mail e endereço nunca são enviados ao modelo; toda interação fica
registrada em `InteracoesIA` (usuário, tipo, pergunta, resposta, fontes,
duração e tokens). Sem chave configurada ou com falha do provedor, os
recursos respondem com texto determinístico de fallback, sem quebrar o sistema.

### Configurar a chave do Google Gemini

A chave nunca vai para o código nem para o repositório. O `appsettings.json`
traz apenas provedor e modelo (seção `Ia`). A chave entra por variável de
ambiente `Ia__ApiKey`:

- **Visual Studio (local):** propriedades do projeto `LocadoraAPI` >
  Depurar > Variáveis de ambiente, adicionar `Ia__ApiKey` com a sua chave
  do Google AI Studio. Alternativa pelo terminal:
  `setx Ia__ApiKey "SUA_CHAVE"` e reabrir o Visual Studio.
- **Hospedagem (MonsterASP.NET):** painel do website > Scripting >
  Environment variables, adicionar `Ia__ApiKey` e reiniciar a aplicação.

### Banco de dados da IA

A migration `AdicionarCamposVeiculoEInteracoesIA` adiciona os campos
`Categoria`, `Lugares`, `Cambio`, `ValorDiaria` e `ConsumoKmLitro` em
`Veiculos` e cria a tabela `InteracoesIA`. Local, no Console do
Gerenciador de Pacotes do Visual Studio:

```
Update-Database
```

No banco publicado, se não for possível rodar a migration, executar o
script equivalente `docs/sql/20261214-campos-veiculo-e-interacoes-ia.sql`
(Import SQL / Run T-SQL no painel). Depois, preencher categoria, lugares,
câmbio, motorização, diária e consumo dos veículos na tela de Veículos para a
recomendação funcionar bem.

Testes da pontuação da recomendação:

```bash
dotnet run --project tests/RecomendacaoTests
```

## Endpoints da API

Todas as rotas (exceto `/auth/login`) exigem o token JWT no cabeçalho:
`Authorization: Bearer {token}`

### Autenticação (`/auth`)

| Método | Rota | Descrição | Acesso |
|---|---|---|---|
| POST | `/auth/login` | Realiza login e retorna token JWT | Público |
| POST | `/auth/alterar-senha` | Altera a senha e retorna novo token | Autenticado |
| PUT | `/auth/atualizar-email` | Atualiza o e-mail (requer senha atual) | Autenticado |

### Veículos (`/veiculos`)

| Método | Rota | Descrição | Acesso |
|---|---|---|---|
| GET | `/veiculos` | Lista todos os veículos (`?status=Disponivel`) | Autenticado |
| GET | `/veiculos/{id}` | Busca veículo por ID | Autenticado |
| GET | `/veiculos/buscar` | Busca por placa, modelo ou marca (`?termo=`) | Autenticado |
| POST | `/veiculos` | Cadastra novo veículo (placa padrão Mercosul) | Autenticado |
| PUT | `/veiculos/{id}` | Atualiza dados do veículo | Autenticado |
| PUT | `/veiculos/{id}/manutencao` | Envia veículo para manutenção | Autenticado |
| PUT | `/veiculos/{id}/disponivel` | Retorna veículo para disponível | Autenticado |
| DELETE | `/veiculos/{id}` | Exclui veículo (não pode estar alugado) | Administrador |

### Locações (`/locacoes`)

| Método | Rota | Descrição | Acesso |
|---|---|---|---|
| GET | `/locacoes` | Lista todas as locações | Autenticado |
| GET | `/locacoes/{id}` | Busca locação por ID | Autenticado |
| GET | `/locacoes/buscar` | Busca por cliente, CPF, placa ou veículo | Autenticado |
| POST | `/locacoes` | Cria nova locação (valida CPF e disponibilidade) | Autenticado |
| PUT | `/locacoes/{id}/concluir` | Conclui a locação e libera o veículo | Autenticado |
| PUT | `/locacoes/{id}/cancelar` | Cancela a locação e libera o veículo | Administrador |
| DELETE | `/locacoes/{id}` | Exclui locação (não pode estar em andamento) | Administrador |

### Clientes (`/clientes`)

| Método | Rota | Descrição | Acesso |
|---|---|---|---|
| GET | `/clientes` | Lista clientes derivados das locações (`?filtro=emlocacao`) | Autenticado |
| GET | `/clientes/buscar` | Busca cliente por nome ou CPF (`?termo=`) | Autenticado |
| PUT | `/clientes/{cpf}/dados` | Atualiza e-mail e endereço do cliente | Autenticado |

### Usuários / Funcionários (`/usuarios`)

| Método | Rota | Descrição | Acesso |
|---|---|---|---|
| GET | `/usuarios` | Lista todos os usuários | Administrador |
| GET | `/usuarios/{id}` | Busca usuário por ID | Administrador |
| POST | `/usuarios` | Cria novo usuário (apenas admin mestre — ID 1) | Administrador |
| PUT | `/usuarios/{id}` | Atualiza dados do usuário | Administrador |
| DELETE | `/usuarios/{id}` | Exclui usuário | Administrador |

### Dashboard (`/dashboard`)

| Método | Rota | Descrição | Acesso |
|---|---|---|---|
| GET | `/dashboard` | Totais da frota: disponíveis, alugados, manutenção | Autenticado |
| GET | `/dashboard/hoje` | Atividades do dia: locações, devoluções, cancelamentos | Autenticado |

### Inteligência Artificial (`/ia`)

| Método | Rota | Descrição | Acesso |
|---|---|---|---|
| POST | `/ia/chat` | Assistente interno com RAG sobre os dados reais | Autenticado |
| POST | `/ia/recomendar` | Recomendação de veículo (top 3 pontuado + justificativa) | Autenticado |

## Estrutura

```
desafio_backend_sprint4_ErickNascimento/
├── LocadoraAPI/          # projeto ASP.NET Core 8 (API + frontend servidos juntos)
│   ├── IA/               # todo o código de IA (Sprint 08)
│   └── appsettings.json  # conexão LocalDB e seção Ia (sem chave)
├── docs/sql/             # scripts SQL equivalentes às migrations
└── tests/                # testes da pontuação da recomendação
```

## Aprendizados / Contexto acadêmico

Projeto desenvolvido no programa Ford Enter, na Sprint 4 de Backend (Implantação e Documentação de Sistemas), e evoluído no Desafio Sprint 08 do curso de IA com assistente e recomendação usando as ferramentas do Google (Gemini). Foram praticados: construção de API REST com ASP.NET Core, Entity Framework Core com Migrations, autenticação JWT com níveis de acesso, hash de senhas com BCrypt, documentação de API com Swagger, integração com modelo de linguagem, RAG sobre dados estruturados, fallback determinístico e governança/LGPD no uso de IA.

## Autor

**Erick Rocha Luciano Nascimento** — Análise e Desenvolvimento de Sistemas (IFBA)
- GitHub: https://github.com/ErickRochaNascimento
- LinkedIn: https://www.linkedin.com/in/erickrochanascimento
