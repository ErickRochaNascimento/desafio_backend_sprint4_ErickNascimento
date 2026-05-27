# 🚗 SGL — Sistema de Gestão de Locação de Veículos

> **Desafio Backend Sprint 4** — Implantação e Documentação de Sistemas  
> Aluno: **Erick Rocha Luciano Nascimento**

---

## 1. Descrição do Projeto

O **SGL (Sistema de Gestão de Locação)** é uma aplicação web completa para gerenciamento de uma locadora de veículos. O sistema é composto por uma **API REST** em ASP.NET Core 8, integrada a um banco de dados SQL Server e a uma **interface web responsiva** (HTML + Bootstrap), todos servidos pelo mesmo servidor.

A aplicação permite o controle de veículos (frota), locações, clientes e funcionários, com autenticação JWT e dois níveis de acesso: **Administrador** e **Funcionário**.

---

## 2. Tecnologias Utilizadas

- **Linguagem:** C# (.NET 8)
- **Framework:** ASP.NET Core 8 Web API
- **Banco de Dados:** SQL Server / SQL Server LocalDB
- **ORM:** Entity Framework Core 8.0.15 com Migrations
- **Segurança:** JWT Bearer Authentication + BCrypt.Net-Next (hash de senhas)
- **Documentação de API:** Swagger / Swashbuckle.AspNetCore 6.9.0
- **Frontend:** HTML5 + Bootstrap 5.3 + JavaScript (Fetch API)
- **Versionamento:** Git / GitHub

| Pacote NuGet | Versão | Finalidade |
|---|---|---|
| BCrypt.Net-Next | 4.0.3 | Hash seguro de senhas |
| Microsoft.AspNetCore.Authentication.JwtBearer | 8.0.15 | Autenticação JWT |
| Microsoft.EntityFrameworkCore.SqlServer | 8.0.15 | Integração com SQL Server |
| Microsoft.EntityFrameworkCore.Tools | 8.0.15 | Migrations e CLI |
| Swashbuckle.AspNetCore | 6.9.0 | Documentação Swagger |

---

## 3. Instruções de Execução

Para rodar o projeto localmente, siga os passos abaixo:

1. Certifique-se de ter o **.NET 8 SDK** e o **SQL Server LocalDB** instalados na máquina.

2. Clone o repositório:
```bash
git clone https://github.com/ErickRochaNascimento/desafio_backend_sprint4_ErickNascimento.git
```

3. Acesse a pasta do projeto:
```bash
cd desafio_backend_sprint4_ErickNascimento/LocadoraAPI
```

4. Verifique a string de conexão em `appsettings.json` (LocalDB já está configurado por padrão):
```json
"DefaultConnection": "Server=(localdb)\\mssqllocaldb;Database=LocadoraDB;Trusted_Connection=True;TrustServerCertificate=True;"
```

5. Execute as migrations para criar o banco de dados:
```bash
dotnet ef database update
```

6. Inicie a aplicação:
```bash
dotnet run
```

7. Acesse no navegador:
   - **Frontend:** `http://localhost:5078`
   - **Swagger:** `http://localhost:5078/swagger`

**Credenciais do administrador padrão (criado automaticamente pelo seed):**
| Campo | Valor |
|---|---|
| E-mail | `admin@locadora.com` |
| Senha | `Admin@123` |

---

## 4. Endpoints da API

Todas as rotas (exceto `/auth/login`) exigem o token JWT no cabeçalho:  
`Authorization: Bearer {token}`

### 4.1 Autenticação (`/auth`)

| Método | Rota | Descrição | Acesso |
|---|---|---|---|
| POST | `/auth/login` | Realiza login e retorna token JWT | Público |
| POST | `/auth/alterar-senha` | Altera a senha e retorna novo token | Autenticado |
| PUT | `/auth/atualizar-email` | Atualiza o e-mail (requer senha atual) | Autenticado |

### 4.2 Veículos (`/veiculos`)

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

### 4.3 Locações (`/locacoes`)

| Método | Rota | Descrição | Acesso |
|---|---|---|---|
| GET | `/locacoes` | Lista todas as locações | Autenticado |
| GET | `/locacoes/{id}` | Busca locação por ID | Autenticado |
| GET | `/locacoes/buscar` | Busca por cliente, CPF, placa ou veículo | Autenticado |
| POST | `/locacoes` | Cria nova locação (valida CPF e disponibilidade) | Autenticado |
| PUT | `/locacoes/{id}/concluir` | Conclui a locação e libera o veículo | Autenticado |
| PUT | `/locacoes/{id}/cancelar` | Cancela a locação e libera o veículo | Administrador |
| DELETE | `/locacoes/{id}` | Exclui locação (não pode estar em andamento) | Administrador |

### 4.4 Clientes (`/clientes`)

| Método | Rota | Descrição | Acesso |
|---|---|---|---|
| GET | `/clientes` | Lista clientes derivados das locações (`?filtro=emlocacao`) | Autenticado |
| GET | `/clientes/buscar` | Busca cliente por nome ou CPF (`?termo=`) | Autenticado |
| PUT | `/clientes/{cpf}/dados` | Atualiza e-mail e endereço do cliente | Autenticado |

### 4.5 Usuários / Funcionários (`/usuarios`)

| Método | Rota | Descrição | Acesso |
|---|---|---|---|
| GET | `/usuarios` | Lista todos os usuários | Administrador |
| GET | `/usuarios/{id}` | Busca usuário por ID | Administrador |
| POST | `/usuarios` | Cria novo usuário (apenas admin mestre — ID 1) | Administrador |
| PUT | `/usuarios/{id}` | Atualiza dados do usuário | Administrador |
| DELETE | `/usuarios/{id}` | Exclui usuário | Administrador |

### 4.6 Dashboard (`/dashboard`)

| Método | Rota | Descrição | Acesso |
|---|---|---|---|
| GET | `/dashboard` | Totais da frota: disponíveis, alugados, manutenção | Autenticado |
| GET | `/dashboard/hoje` | Atividades do dia: locações, devoluções, cancelamentos | Autenticado |
