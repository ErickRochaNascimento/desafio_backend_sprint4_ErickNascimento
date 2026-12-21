const API = window.location.origin;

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

// Interceptor global para tratar erros de autenticacao
async function fetchWithAuth(url, options = {}) {
    const token = getToken();
    if (!token) {
        logout();
        return null;
    }

    const headers = {
        'Content-Type': 'application/json',
        'Authorization': `Bearer ${token}`,
        ...options.headers
    };

    try {
        const response = await fetch(url, { ...options, headers });

        // Se for 401 (Nao autorizado), limpa a sessao e vai para o login
        if (response.status === 401) {
            logout();
            return null;
        }

        // Se for 403 (Proibido), verifica se e o caso do primeiro acesso pendente
        if (response.status === 403) {
            const clone = response.clone();
            try {
                const data = await clone.json();
                if (data.redirecionarPara) {
                    window.location.href = '/alterar-senha.html?primeiro=true';
                    return null;
                }
            } catch (e) { /* Segue o fluxo se não for JSON de redirecionamento */ }
        }

        return response;
    } catch (error) {
        console.error("Erro na requisicao:", error);
        return null;
    }
}

function checkAdmin() {
    if (getPerfil() !== 'Administrador') { window.location.href = '/dashboard.html'; }
}

function logout() {
    localStorage.clear();
    sessionStorage.clear();
    window.location.href = '/index.html';
}

function renderNavbar(paginaAtiva) {
    const isAdmin = getPerfil() === 'Administrador';

    document.getElementById('navbar').innerHTML = `
        <nav class="navbar navbar-expand-lg navbar-dark bg-dark"">
            <div class="container">
<a class="navbar-brand fw-bold d-flex align-items-center" href="/dashboard.html">
	                    <div  style="width: 50px; height: 50px; overflow: hidden;">
	                        <img src="/img/logo-pequena.svg" alt="Logo" width="50" height="50" style="max-width: 100%; border-radius: 50%;">
	                    </div>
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
                                    ${isAdmin ? 'Admin' : 'Funcionario'}
                                </span>
                            </a>
                            <ul class="dropdown-menu dropdown-menu-end">
                                <li><a class="dropdown-item" href="/alterar-senha.html">Alterar Senha</a></li>
                                <li><a class="dropdown-item" href="/editar-email.html">Alterar E-mail</a></li>
                                <li><hr class="dropdown-divider"></li>
                                <li><a class="dropdown-item text-danger" href="#" onclick="logout()">Sair</a></li>
                            </ul>
                        </li>
                    </ul>
                </div>
            </div>
        </nav>`;
}

// ── Formatação das tabelas ────────────────────────────────────────
// Textos sempre com a primeira letra maiúscula, independente de como
// foram cadastrados; placa toda em maiúsculas.
function capitalizar(texto) {
    if (!texto) return '';
    const t = String(texto).trim().toLowerCase();
    return t.replace(/(^|\s)(\S)/g, (m, espaco, letra) => espaco + letra.toUpperCase());
}
function placaMaiuscula(placa) {
    return (placa || '').toUpperCase();
}
function escaparTexto(texto) {
    const div = document.createElement('div');
    div.textContent = texto ?? '';
    return div.innerHTML;
}

// ── Paginação das tabelas: 15, 30 ou 50 linhas por página ────────
// Uso: const pag = criarPaginacao('paginacao', renderizar);
//      pag.aplicar(lista) devolve a fatia da página atual e desenha
//      o select de linhas e os botões de página no elemento indicado.
function criarPaginacao(elementoId, aoMudar) {
    const estado = { pagina: 1, porPagina: 15, total: 0 };
    function desenhar() {
        const el = document.getElementById(elementoId);
        if (!el) return;
        const paginas = Math.max(1, Math.ceil(estado.total / estado.porPagina));
        if (estado.pagina > paginas) estado.pagina = paginas;
        el.innerHTML = `
            <div class="d-flex flex-wrap align-items-center gap-2 mt-3">
                <label class="small text-muted">Linhas por página</label>
                <select class="form-select form-select-sm" style="width:auto" data-pag-select>
                    ${[15, 30, 50].map(n =>
                        `<option value="${n}"${n === estado.porPagina ? ' selected' : ''}>${n}</option>`).join('')}
                </select>
                <span class="small text-muted">${estado.total} registro(s)</span>
                <div class="ms-auto d-flex align-items-center gap-1">
                    <button type="button" class="btn btn-sm btn-outline-secondary" data-pag="anterior"
                        ${estado.pagina <= 1 ? 'disabled' : ''}>Anterior</button>
                    <span class="small px-1">Página ${estado.pagina} de ${paginas}</span>
                    <button type="button" class="btn btn-sm btn-outline-secondary" data-pag="proxima"
                        ${estado.pagina >= paginas ? 'disabled' : ''}>Próxima</button>
                </div>
            </div>`;
        el.querySelector('[data-pag-select]').addEventListener('change', e => {
            estado.porPagina = parseInt(e.target.value) || 15;
            estado.pagina = 1;
            aoMudar();
        });
        el.querySelectorAll('[data-pag]').forEach(btn =>
            btn.addEventListener('click', () => {
                estado.pagina += btn.dataset.pag === 'proxima' ? 1 : -1;
                aoMudar();
            }));
    }
    return {
        aplicar(lista) {
            estado.total = lista.length;
            const paginas = Math.max(1, Math.ceil(estado.total / estado.porPagina));
            if (estado.pagina > paginas) estado.pagina = paginas;
            desenhar();
            const inicio = (estado.pagina - 1) * estado.porPagina;
            return lista.slice(inicio, inicio + estado.porPagina);
        },
        reiniciar() { estado.pagina = 1; }
    };
}

// Modal de confirmação/aviso no visual do site (substitui confirm()/alert() nativos)
function mostrarModalConfirmacao(mensagem, textoBotao, mostrarCancelar) {
    return new Promise(resolve => {
        document.getElementById('modalConfirmacaoSgl')?.remove();
        const div = document.createElement('div');
        div.innerHTML =
            '<div class="modal fade" id="modalConfirmacaoSgl" tabindex="-1">' +
            '<div class="modal-dialog modal-dialog-centered"><div class="modal-content">' +
            '<div class="modal-header"><h5 class="modal-title">SGL</h5>' +
            '<button type="button" class="btn-close" data-bs-dismiss="modal"></button></div>' +
            '<div class="modal-body"></div>' +
            '<div class="modal-footer">' +
            (mostrarCancelar ? '<button type="button" class="btn btn-outline-secondary" data-resposta="nao">Cancelar</button>' : '') +
            '<button type="button" class="btn btn-dark" data-resposta="sim"></button>' +
            '</div></div></div></div>';
        document.body.appendChild(div.firstElementChild);
        const modalEl = document.getElementById('modalConfirmacaoSgl');
        modalEl.querySelector('.modal-body').textContent = mensagem;
        modalEl.querySelector('[data-resposta="sim"]').textContent = textoBotao;
        const modal = new bootstrap.Modal(modalEl);
        let resposta = false;
        modalEl.querySelectorAll('[data-resposta]').forEach(btn =>
            btn.addEventListener('click', () => { resposta = btn.dataset.resposta === 'sim'; modal.hide(); }));
        modalEl.addEventListener('hidden.bs.modal', () => { modalEl.remove(); resolve(resposta); }, { once: true });
        modal.show();
    });
}
function confirmarModal(mensagem, textoBotao = 'Confirmar') {
    return mostrarModalConfirmacao(mensagem, textoBotao, true);
}
function avisoModal(mensagem) {
    return mostrarModalConfirmacao(mensagem, 'OK', false);
}

// ── Assistente interno (IA): popup na lateral direita ─────────────
// Ícone no canto inferior direito abre o chat por cima da página.
// Conversa aparente, estilo WhatsApp, sem acordeão. O contexto usa
// as últimas 10 perguntas/respostas e fica guardado na sessão
// (sessionStorage) até o fim da sessão ou até clicar em limpar.
// Pelo chat dá para cadastrar VEÍCULO (coleta guiada, resumo e
// confirmação na tela antes de gravar). Locação e cliente, não.
(function () {
    if (!getToken()) return;

    const CHAVE_SESSAO = 'sglChatHistorico';
    let historico = [];
    try { historico = JSON.parse(sessionStorage.getItem(CHAVE_SESSAO) || '[]'); } catch (e) { historico = []; }
    let cadastro = null; // estado da coleta guiada de veículo

    const estilo = document.createElement('style');
    estilo.textContent = `
        #sglChatBotao{position:fixed;right:20px;bottom:20px;z-index:1050;width:56px;height:56px;
            border:none;border-radius:50%;background:#212529;color:#fff;box-shadow:0 4px 14px rgba(0,0,0,.35);
            display:flex;align-items:center;justify-content:center;cursor:pointer}
        #sglChatPainel{position:fixed;top:0;right:0;bottom:0;z-index:1051;width:min(400px,100vw);
            background:#ece5dd;box-shadow:-4px 0 18px rgba(0,0,0,.3);display:flex;flex-direction:column;
            transform:translateX(105%);transition:transform .25s ease}
        #sglChatPainel.aberto{transform:translateX(0)}
        #sglChatCabecalho{background:#212529;color:#fff;padding:12px 16px;display:flex;align-items:center;gap:8px}
        #sglChatMensagens{flex:1;overflow-y:auto;padding:14px;display:flex;flex-direction:column;gap:8px}
        .sgl-msg{max-width:85%;padding:8px 12px;border-radius:10px;white-space:pre-wrap;word-break:break-word;
            font-size:.92rem;box-shadow:0 1px 2px rgba(0,0,0,.15)}
        .sgl-msg-usuario{align-self:flex-end;background:#d9fdd3;border-top-right-radius:0}
        .sgl-msg-assistente{align-self:flex-start;background:#fff;border-top-left-radius:0}
        .sgl-msg-fontes{font-size:.7rem;color:#6c757d;margin-top:4px}
        #sglChatRodape{padding:10px;background:#f0f2f5;display:flex;gap:8px}
        #sglChatEntrada{flex:1;border-radius:20px;border:1px solid #ced4da;padding:8px 14px}`;
    document.head.appendChild(estilo);

    const botao = document.createElement('button');
    botao.id = 'sglChatBotao';
    botao.title = 'Assistente interno (IA)';
    botao.setAttribute('aria-label', 'Abrir assistente interno');
    botao.innerHTML = '<svg width="26" height="26" viewBox="0 0 24 24" fill="currentColor"><path d="M12 2a10 10 0 0 0-8.6 15.1L2 22l5.1-1.3A10 10 0 1 0 12 2zm0 18.2c-1.6 0-3.1-.4-4.4-1.2l-.3-.2-3 .8.8-2.9-.2-.3A8.2 8.2 0 1 1 12 20.2z"/></svg>';
    document.body.appendChild(botao);

    const painel = document.createElement('div');
    painel.id = 'sglChatPainel';
    painel.innerHTML = `
        <div id="sglChatCabecalho">
            <strong class="me-auto">Assistente interno (IA)</strong>
            <button type="button" class="btn btn-sm btn-outline-light" id="sglChatLimpar">Limpar chat</button>
            <button type="button" class="btn btn-sm btn-outline-light" id="sglChatFechar" aria-label="Fechar">✕</button>
        </div>
        <div id="sglChatMensagens"></div>
        <div id="sglChatRodape">
            <input type="text" id="sglChatEntrada" maxlength="500"
                   placeholder="Pergunte ao Assistente">
            <button type="button" class="btn btn-dark rounded-pill" id="sglChatEnviar">Enviar</button>
        </div>`;
    document.body.appendChild(painel);

    const caixa = painel.querySelector('#sglChatMensagens');
    const entrada = painel.querySelector('#sglChatEntrada');

    function escapar(texto) {
        const div = document.createElement('div');
        div.textContent = texto ?? '';
        return div.innerHTML;
    }
    function bolha(texto, doUsuario, fontes, acoes) {
        const el = document.createElement('div');
        el.className = 'sgl-msg ' + (doUsuario ? 'sgl-msg-usuario' : 'sgl-msg-assistente');
        el.innerHTML = escapar(texto) + (fontes && fontes.length
            ? `<div class="sgl-msg-fontes">Fontes: ${fontes.map(escapar).join(' | ')}</div>` : '');
        // Botões de ação (ex.: editar a entidade citada), no mesmo
        // estilo do "Usar este veículo" da recomendação. O chat só
        // leva à tela; quem edita é o usuário.
        if (acoes && acoes.length) {
            const botoes = document.createElement('div');
            botoes.className = 'mt-2 d-flex flex-wrap gap-2';
            acoes.forEach(a => {
                const link = document.createElement('a');
                link.className = 'btn btn-sm btn-outline-dark';
                link.href = a.url;
                link.textContent = a.rotulo;
                botoes.appendChild(link);
            });
            el.appendChild(botoes);
        }
        caixa.appendChild(el);
        caixa.scrollTop = caixa.scrollHeight;
        return el;
    }
    function salvarSessao() {
        try { sessionStorage.setItem(CHAVE_SESSAO, JSON.stringify(historico)); } catch (e) { }
    }
    function boasVindas() {
        bolha('Olá! Pergunte sobre clientes, veículos, locações, devoluções e vencidas. ' +
              'Para cadastrar um veículo, escreva "cadastrar veículo".', false);
    }
    if (historico.length === 0) boasVindas();
    historico.forEach(h => { bolha(h.pergunta, true); bolha(h.resposta, false, h.fontes, h.acoes); });

    botao.addEventListener('click', () => { painel.classList.add('aberto'); entrada.focus(); });
    painel.querySelector('#sglChatFechar').addEventListener('click', () => painel.classList.remove('aberto'));
    painel.querySelector('#sglChatLimpar').addEventListener('click', () => {
        historico = [];
        cadastro = null;
        sessionStorage.removeItem(CHAVE_SESSAO);
        caixa.innerHTML = '';
        boasVindas();
    });

    // ── Cadastro guiado de veículo pelo chat ──
    const CAMPOS = [
        { chave: 'marca', rotulo: 'Marca', pergunta: 'Qual é a marca do veículo? (ex.: Fiat)' },
        { chave: 'modelo', rotulo: 'Modelo', pergunta: 'Qual é o modelo? (ex.: Mobi)' },
        { chave: 'ano', rotulo: 'Ano', pergunta: 'Qual é o ano? (ex.: 2024)',
          validar: v => /^\d{4}$/.test(v) && +v >= 1990 && +v <= 2035, converter: v => parseInt(v) },
        { chave: 'placa', rotulo: 'Placa', pergunta: 'Qual é a placa? (ex.: ABC1D23)',
          validar: v => /^[A-Za-z]{3}-?\d[A-Za-z0-9]\d{2}$/.test(v.trim()),
          converter: v => v.trim().toUpperCase().replace('-', '') },
        { chave: 'cor', rotulo: 'Cor', pergunta: 'Qual é a cor?' },
        { chave: 'categoria', rotulo: 'Categoria',
          pergunta: 'Qual é a categoria? Economico, Intermediario, SUV ou Utilitario',
          validar: v => ['economico', 'intermediario', 'suv', 'utilitario'].includes(v.trim().toLowerCase()),
          converter: v => ({ economico: 'Economico', intermediario: 'Intermediario', suv: 'SUV', utilitario: 'Utilitario' })[v.trim().toLowerCase()] },
        { chave: 'lugares', rotulo: 'Lugares', pergunta: 'Quantos lugares? (ex.: 5)',
          validar: v => /^\d+$/.test(v) && +v >= 1 && +v <= 20, converter: v => parseInt(v) },
        { chave: 'cambio', rotulo: 'Câmbio', pergunta: 'Câmbio Manual ou Automatico?',
          validar: v => ['manual', 'automatico', 'automático'].includes(v.trim().toLowerCase()),
          converter: v => v.trim().toLowerCase().startsWith('manual') ? 'Manual' : 'Automatico' },
        { chave: 'motorizacao', rotulo: 'Motorização',
          pergunta: 'Qual é o tipo de motorização? Híbrido, Elétrico ou Combustão',
          validar: v => ['hibrido', 'híbrido', 'eletrico', 'elétrico', 'combustao', 'combustão']
              .includes(v.trim().toLowerCase()),
          converter: v => ({ hibrido: 'Hibrido', 'híbrido': 'Hibrido',
                             eletrico: 'Eletrico', 'elétrico': 'Eletrico',
                             combustao: 'Combustao', 'combustão': 'Combustao' })[v.trim().toLowerCase()] },
        { chave: 'valorDiaria', rotulo: 'Diária (R$)', pergunta: 'Qual é o valor da diária em reais? (ex.: 119.90)',
          validar: v => !isNaN(parseFloat(v.replace(',', '.'))) && parseFloat(v.replace(',', '.')) >= 0,
          converter: v => parseFloat(v.replace(',', '.')) },
        { chave: 'consumoKmLitro', rotulo: 'Consumo (km/l)', pergunta: 'Qual é o consumo em km/l? (ex.: 14.5)',
          validar: v => !isNaN(parseFloat(v.replace(',', '.'))) && parseFloat(v.replace(',', '.')) >= 0,
          converter: v => parseFloat(v.replace(',', '.')) }
    ];

    function iniciarCadastro() {
        cadastro = { passo: 0, dados: {} };
        bolha('Vamos cadastrar um veículo. Responda uma pergunta por vez; ' +
              'escreva "cancelar" para desistir.\n' + CAMPOS[0].pergunta, false);
    }

    async function responderCadastro(texto) {
        if (/^cancelar$/i.test(texto.trim())) {
            cadastro = null;
            bolha('Cadastro cancelado. Nada foi gravado.', false);
            return;
        }
        const campo = CAMPOS[cadastro.passo];
        if (campo.validar && !campo.validar(texto)) {
            bolha('Valor inválido para ' + campo.rotulo + '. ' + campo.pergunta, false);
            return;
        }
        cadastro.dados[campo.chave] = campo.converter ? campo.converter(texto) : texto.trim();
        cadastro.passo++;
        if (cadastro.passo < CAMPOS.length) {
            bolha(CAMPOS[cadastro.passo].pergunta, false);
            return;
        }
        const d = cadastro.dados;
        const resumo = CAMPOS.map(c => `${c.rotulo}: ${d[c.chave]}`).join('\n');
        const el = bolha('Confira os dados do veículo:\n' + resumo, false);
        const botoes = document.createElement('div');
        botoes.className = 'mt-2 d-flex gap-2';
        botoes.innerHTML = '<button type="button" class="btn btn-sm btn-dark">Confirmar cadastro</button>' +
                           '<button type="button" class="btn btn-sm btn-outline-secondary">Cancelar</button>';
        el.appendChild(botoes);
        caixa.scrollTop = caixa.scrollHeight;
        const [btnConfirmar, btnCancelar] = botoes.querySelectorAll('button');
        btnCancelar.addEventListener('click', () => {
            botoes.remove(); cadastro = null;
            bolha('Cadastro cancelado. Nada foi gravado.', false);
        });
        btnConfirmar.addEventListener('click', async () => {
            botoes.remove();
            const dados = cadastro.dados;
            cadastro = null;
            try {
                const res = await fetchWithAuth(`${API}/veiculos`, {
                    method: 'POST', body: JSON.stringify(dados)
                });
                if (res && res.ok) {
                    const v = await res.json();
                    bolha(`Veículo cadastrado: ${v.marca} ${v.modelo} ${v.ano}, placa ${v.placa}, ` +
                          `status ${v.status}. Ele já aparece na tela de veículos.`, false);
                } else {
                    let mensagem = 'Não foi possível cadastrar o veículo.';
                    try { const erro = await res.json(); if (erro.mensagem) mensagem = erro.mensagem; } catch (e) { }
                    bolha(mensagem + ' Confira os dados e tente de novo com "cadastrar veículo".', false);
                }
            } catch (e) {
                bolha('Não foi possível cadastrar o veículo agora. Tente novamente.', false);
            }
        });
    }

    async function enviar() {
        const texto = entrada.value.trim();
        if (!texto) return;
        entrada.value = '';
        bolha(texto, true);

        if (cadastro) { await responderCadastro(texto); return; }
        if (/(cadastr|adicion|inclu|registr|novo|nova).{0,20}(ve[ií]culo|carro)/i.test(texto)) {
            iniciarCadastro();
            return;
        }

        const aguardando = bolha('Consultando...', false);
        try {
            const res = await fetchWithAuth(`${API}/ia/chat`, {
                method: 'POST',
                body: JSON.stringify({
                    pergunta: texto,
                    historico: historico.slice(-10).map(h => ({ pergunta: h.pergunta, resposta: h.resposta }))
                })
            });
            if (!res || !res.ok) throw new Error('falha');
            const data = await res.json();
            aguardando.remove();
            bolha(data.resposta, false, data.fontes, data.acoes);
            historico.push({ pergunta: texto, resposta: data.resposta,
                             fontes: data.fontes || [], acoes: data.acoes || [] });
            salvarSessao();
        } catch (e) {
            aguardando.remove();
            bolha('Assistente indisponível no momento. Tente novamente.', false);
        }
    }

    painel.querySelector('#sglChatEnviar').addEventListener('click', enviar);
    entrada.addEventListener('keydown', e => { if (e.key === 'Enter') enviar(); });
})();
