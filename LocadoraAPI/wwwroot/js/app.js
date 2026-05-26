const API = 'http://localhost:5078';

function getToken() { return localStorage.getItem('token'); }
function getPerfil() { return localStorage.getItem('perfil'); }
function getNome() { return localStorage.getItem('nome'); }

function getHeaders() {
    return {
        'Content-Type': 'application/json',
        'Authorization': `Bearer ${getToken()}`
    };
}

function checkAuth() {
    if (!getToken()) {
        window.location.href = '/index.html';
        return;
    }
}

// Interceptor global para tratar erros de autenticação
async function fetchWithAuth(url, options = {}) {
    try {
        const headers = {
            'Content-Type': 'application/json',
            'Authorization': `Bearer ${getToken()}`,
            ...options.headers
        };

        const response = await fetch(url, { ...options, headers });

        if (response.status === 401) {
            console.error("Sessão expirada. Redirecionando para login...");
            logout();
            return null;
        }

        if (response.status === 403) {
            // Clonamos a resposta para poder ler o corpo sem "consumi-lo"
            const clone = response.clone();
            try {
                const data = await clone.json();
                if (data.redirecionarPara) {
                    console.warn("Acesso bloqueado:", data.mensagem);
                    window.location.href = '/alterar-senha.html?primeiro=true';
                    return null;
                }
            } catch (e) {
                // Se não for JSON ou não tiver redirecionarPara, apenas segue o fluxo
            }
        }

        return response;
    } catch (error) {
        console.error("Erro na requisição fetchWithAuth:", error);
        return null;
    }
}

function checkAdmin() {
    if (getPerfil() !== 'Administrador') { window.location.href = '/dashboard.html'; }
}

function logout() {
    localStorage.clear();
    window.location.href = '/index.html';
}

function renderNavbar(paginaAtiva) {
    const isAdmin = getPerfil() === 'Administrador';

    document.getElementById('navbar').innerHTML = `
        <nav class="navbar navbar-expand-lg navbar-dark bg-dark">
            <div class="container">
                <a class="navbar-brand fw-bold" href="/dashboard.html">
                    Locadora
                </a>
                <button class="navbar-toggler" type="button" data-bs-toggle="collapse" data-bs-target="#navMenu">
                    <span class="navbar-toggler-icon"></span>
                </button>
                <div class="collapse navbar-collapse" id="navMenu">
                    <ul class="navbar-nav me-auto">
                        <li class="nav-item">
                            <a class="nav-link ${paginaAtiva === 'dashboard' ? 'active' : ''}" href="/dashboard.html">Dashboard</a>
                        </li>
                        <li class="nav-item">
                            <a class="nav-link ${paginaAtiva === 'veiculos' ? 'active' : ''}" href="/veiculos.html">Veículos</a>
                        </li>
                        <li class="nav-item">
                            <a class="nav-link ${paginaAtiva === 'locacoes' ? 'active' : ''}" href="/locacoes.html">Locações</a>
                        </li>
                        <li class="nav-item">
                            <a class="nav-link ${paginaAtiva === 'clientes' ? 'active' : ''}" href="/clientes.html">Clientes</a>
                        </li>
                        ${isAdmin ? `
                        <li class="nav-item">
                            <a class="nav-link ${paginaAtiva === 'funcionarios' ? 'active' : ''}" href="/funcionarios.html">Funcionários</a>
                        </li>` : ''}
                    </ul>
                    <ul class="navbar-nav">
                        <li class="nav-item dropdown">
                            <a class="nav-link dropdown-toggle" href="#" data-bs-toggle="dropdown">
                                 ${getNome()}
                                <span class="badge ${isAdmin ? 'bg-danger' : 'bg-secondary'} ms-1">
                                    ${isAdmin ? 'Admin' : 'Funcionário'}
                                </span>
                            </a>
                            <ul class="dropdown-menu dropdown-menu-end">
                                <li><a class="dropdown-item" href="/alterar-senha.html">Alterar Senha</a></li>
                                <li><hr class="dropdown-divider"></li>
                                <li><a class="dropdown-item text-danger" href="#" onclick="logout()">Sair</a></li>
                            </ul>
                        </li>
                    </ul>
                </div>
            </div>
        </nav>`;
}