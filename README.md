# SGL — Sistema de Gerenciamento de Locadora

Aplicação web completa para gerenciamento de uma locadora de veículos, com API REST em ASP.NET Core 8, banco de dados SQL Server e interface web responsiva servidos pelo mesmo servidor.

> **Contexto:** Ford Enter — Desafio Backend Sprint 4 (Implantação e Documentação de Sistemas), evoluído no Desafio Sprint 08 com recursos de IA (Google Gemini)
>
> **Aplicação publicada:** https://sgl.runasp.net/ (MonsterASP.NET)

## Sobre

O SGL (Sistema de Gestão de Locação) permite o controle de veículos (frota), locações, clientes e funcionários, com autenticação JWT e dois níveis de acesso: **Administrador** e **Funcionário**.

## Funcionalidades

- Cadastro, busca, atualização e exclusão de veículos, com controle de status (disponível, alugado, em manutenção)
- Criação, conclusão e cancelamento de locações, com validação de CPF e de disponibilidade do veículo
- Consulta e atualização de dados de clientes a partir das locações
- Gerenciamento de usuários e funcionários, restrito ao administrador
- Dashboard com totais da frota e atividades do dia (locações, devoluções e cancelamentos)
- Assistente interno com IA por recuperação estruturada sobre os dados reais da frota, dos clientes, dos funcionários e das locações, com fontes; pelo chat, a única escrita é o cadastro de veículo, com resumo e confirmação
- Recomendação de veículo com IA: o código filtra os disponíveis no período e pontua de 0 a 100 (lugares, câmbio, categoria/uso, diária, consumo, motorização e ano) e o Gemini reordena os candidatos e justifica a ordem, com validação da resposta e fallback para a ordem por pontuação
- Motorização do veículo (combustão, híbrido ou elétrico) no cadastro, na tabela, no chat e na recomendação
- Locação com início futuro nasce Pendente e vira Em andamento na data de início, com filtro Pendentes na tela de Locações
- Ordenação nas telas de Veículos (padrão: criado recentemente) e Locações (padrão: locação mais recente), além de busca por categoria em Veículos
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
- Hospedagem MonsterASP.NET, com deploy a partir do GitHub (Pull latest e Build & publish no painel)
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

1. **Assistente interno** — chat em popup que responde em linguagem
   natural a partir dos dados reais (clientes, veículos, funcionários,
   locações, devoluções e vencidas), citando as fontes e usando o
   contexto da conversa. A recuperação é estruturada: o código busca os
   fatos no banco e monta um contexto enxuto, sem embeddings nem busca
   vetorial, e o modelo redige a resposta. Pelo chat, a única escrita é
   o cadastro de veículo, em uma mensagem só ou passo a passo, sempre
   com resumo e confirmação antes de gravar; cadastro de cliente ou
   funcionário e criação, conclusão ou cancelamento de locação pelo
   chat são recusados e orientados para as telas próprias.
2. **Recomendação de veículo com IA** — primeiro o período, depois as
   preferências (lugares, câmbio, categoria, uso, motorização e
   orçamento da diária). O código filtra somente os veículos disponíveis
   no período inteiro, pontua cada candidato de 0 a 100 (lugares,
   câmbio, categoria/uso, diária, consumo, motorização e ano) e monta
   os selos de critério atendido ou não atendido. Com mais de um
   candidato, os pontuados vão ao Gemini sem placa e sem dado pessoal, e
   o modelo decide a ordem final e escreve a justificativa curta exibida
   em "Por que esta ordem (IA)". A resposta é validada (somente os
   veículos enviados, cada um uma vez, sem preço nem número fora dos
   dados); se o modelo falhar ou inventar veículo, vale a ordem
   determinística por pontuação, com aviso discreto na tela. Se nenhum
   veículo atender a todos os critérios, são mostrados os mais próximos,
   nomeando o critério não atendido. O botão "Usar este veículo" abre a
   nova locação com o veículo pré-selecionado.

Governança: a IA nunca cria, conclui ou cancela locação sozinha; CPF,
e-mail, endereço e telefone nunca são enviados ao modelo, e dado pessoal
digitado no chat não identifica pessoa e é redigido do prompt, da
resposta e da auditoria. Toda interação do chat e da recomendação fica
registrada em `InteracoesIA` (usuário, tipo, pergunta ou critérios,
resposta, fontes, modelo, duração e tokens de entrada e saída quando o
provedor retorna). Sem chave configurada ou com falha do provedor, a
recomendação mantém a ordem por pontuação e o chat responde com texto
determinístico de fallback, sem quebrar o sistema.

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

Testes automatizados da pontuação da recomendação (`tests/RecomendacaoTests`, verificações de filtro de lugares, orçamento e motorização, pontuação por uso, nota de 0 a 100, selos por critério e formatação em português brasileiro):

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
| POST | `/ia/chat` | Assistente interno sobre os dados reais, com fontes | Autenticado |
| POST | `/ia/recomendar` | Recomendação de veículo (pontuação do código, ordem e justificativa da IA) | Autenticado |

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

Projeto desenvolvido no programa Ford Enter, na Sprint 4 de Backend (Implantação e Documentação de Sistemas), e evoluído no Desafio Sprint 08 do curso de IA com assistente e recomendação usando as ferramentas do Google (Gemini). Foram praticados: construção de API REST com ASP.NET Core, Entity Framework Core com Migrations, autenticação JWT com níveis de acesso, hash de senhas com BCrypt, documentação de API com Swagger, integração com modelo de linguagem, recuperação estruturada sobre dados do banco, recomendação com reordenação e justificativa do modelo validadas em código, fallback determinístico e governança/LGPD no uso de IA.

## Autor

**Erick Rocha Luciano Nascimento** — Análise e Desenvolvimento de Sistemas (IFBA)
- GitHub: https://github.com/ErickRochaNascimento
- LinkedIn: https://www.linkedin.com/in/erickrochanascimento
