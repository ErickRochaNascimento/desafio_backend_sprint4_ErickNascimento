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
    const bruto = String(texto).trim();
    if (/^mercedes-benz$/i.test(bruto)) return 'Mercedes-Benz';
    const siglas = { gwm: 'GWM', byd: 'BYD', bmw: 'BMW', suv: 'SUV', vw: 'VW' };
    return bruto.split(/\s+/).map(palavra =>
        siglas[palavra.toLowerCase()]
        || palavra.charAt(0).toUpperCase() + palavra.slice(1).toLowerCase()
    ).join(' ');
}
function placaMaiuscula(placa) {
    return (placa || '').toUpperCase();
}
function escaparTexto(texto) {
    const div = document.createElement('div');
    div.textContent = texto ?? '';
    return div.innerHTML;
}

// ── Busca das tabelas: todos os aspectos da entidade ─────────────
// Compara sem caixa e sem acento; cada palavra do termo precisa
// aparecer em algum dos valores (ex.: "mobi branco" acha o Mobi
// branco). Pontuação é ignorada, então CPF/placa casam com ou sem
// formatação.
function normalizarBusca(texto) {
    return String(texto ?? '')
        .normalize('NFD').replace(/[̀-ͯ]/g, '')
        .toLowerCase().replace(/[^a-z0-9]+/g, ' ').trim();
}
function combinaBusca(termo, valores) {
    const palavras = normalizarBusca(termo).split(' ').filter(Boolean);
    if (!palavras.length) return true;
    const texto = ' ' + valores.map(normalizarBusca).join(' ') + ' ';
    const compacto = texto.replace(/ /g, '');
    return palavras.every(p => texto.includes(p) || compacto.includes(p));
}
function dataBuscavel(valor) {
    if (!valor) return '';
    const d = new Date(valor);
    if (isNaN(d)) return String(valor);
    return `${d.toLocaleDateString('pt-BR')} ${d.toISOString().slice(0, 10)}`;
}
// Plural correto e moeda no padrão brasileiro (R$ 199,90).
function plural(quantidade, singular, pluralTexto) {
    return `${quantidade} ${quantidade === 1 ? singular : pluralTexto}`;
}
function moeda(valor) {
    return Number(valor ?? 0).toLocaleString('pt-BR',
        { style: 'currency', currency: 'BRL' });
}
function numeroBuscavel(valor) {
    const n = Number(valor ?? 0);
    return `${n} ${n.toFixed(2)} ${n.toFixed(2).replace('.', ',')}`;
}

// ── Paginação das tabelas: 15, 30 ou 50 linhas por página ────────
// O select de linhas por página fica EM CIMA da tabela, junto da
// busca e dos filtros; anterior/próxima ficam embaixo.
// Uso: const pag = criarPaginacao('paginacaoTopo', 'paginacao', renderizar);
function criarPaginacao(elementoTopoId, elementoBaixoId, aoMudar) {
    const estado = { pagina: 1, porPagina: 15, total: 0 };
    function desenhar() {
        const paginas = Math.max(1, Math.ceil(estado.total / estado.porPagina));
        if (estado.pagina > paginas) estado.pagina = paginas;
        const topo = document.getElementById(elementoTopoId);
        if (topo) {
            topo.innerHTML = `
            <div class="d-flex flex-wrap align-items-center gap-2 mb-2">
                <label class="small text-muted">Linhas por página</label>
                <select class="form-select form-select-sm" style="width:auto" data-pag-select>
                    ${[15, 30, 50].map(n =>
                        `<option value="${n}"${n === estado.porPagina ? ' selected' : ''}>${n}</option>`).join('')}
                </select>
                <span class="small text-muted">${plural(estado.total, 'registro', 'registros')}</span>
            </div>`;
            topo.querySelector('[data-pag-select]').addEventListener('change', e => {
                estado.porPagina = parseInt(e.target.value) || 15;
                estado.pagina = 1;
                aoMudar();
            });
        }
        const baixo = document.getElementById(elementoBaixoId);
        if (baixo) {
            baixo.innerHTML = `
            <div class="d-flex flex-wrap align-items-center gap-2 mt-3">
                <span class="small text-muted">${plural(estado.total, 'registro', 'registros')}</span>
                <div class="ms-auto d-flex align-items-center gap-1">
                    <button type="button" class="btn btn-sm btn-outline-secondary" data-pag="anterior"
                        ${estado.pagina <= 1 ? 'disabled' : ''}>Anterior</button>
                    <span class="small px-1">Página ${estado.pagina} de ${paginas}</span>
                    <button type="button" class="btn btn-sm btn-outline-secondary" data-pag="proxima"
                        ${estado.pagina >= paginas ? 'disabled' : ''}>Próxima</button>
                </div>
            </div>`;
            baixo.querySelectorAll('[data-pag]').forEach(btn =>
                btn.addEventListener('click', () => {
                    estado.pagina += btn.dataset.pag === 'proxima' ? 1 : -1;
                    aoMudar();
                }));
        }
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

// Exclusão de entidade: confirmação + senha do próprio usuário
// logado. A senha é validada no backend; errada, nada é excluído e
// o modal reabre com o erro para tentar de novo ou cancelar.
// Devolve true se excluiu, false se cancelou; lança Error com a
// mensagem do servidor nos demais erros.
function pedirSenhaExclusao(mensagem, erroAnterior) {
    return new Promise(resolve => {
        document.getElementById('modalExclusaoSgl')?.remove();
        const div = document.createElement('div');
        div.innerHTML =
            '<div class="modal fade" id="modalExclusaoSgl" tabindex="-1">' +
            '<div class="modal-dialog modal-dialog-centered"><div class="modal-content">' +
            '<div class="modal-header"><h5 class="modal-title">Confirmar exclusão</h5>' +
            '<button type="button" class="btn-close" data-bs-dismiss="modal"></button></div>' +
            '<div class="modal-body">' +
            '<p class="mb-2"></p>' +
            (erroAnterior ? '<div class="alert alert-danger py-2"></div>' : '') +
            '<label class="form-label">Digite a sua senha para excluir</label>' +
            '<input type="password" class="form-control" autocomplete="current-password">' +
            '</div>' +
            '<div class="modal-footer">' +
            '<button type="button" class="btn btn-outline-secondary" data-resposta="nao">Cancelar</button>' +
            '<button type="button" class="btn btn-danger" data-resposta="sim">Excluir</button>' +
            '</div></div></div></div>';
        document.body.appendChild(div.firstElementChild);
        const modalEl = document.getElementById('modalExclusaoSgl');
        modalEl.querySelector('.modal-body p').textContent = mensagem;
        if (erroAnterior)
            modalEl.querySelector('.alert').textContent = erroAnterior;
        const campoSenha = modalEl.querySelector('input[type="password"]');
        const modal = new bootstrap.Modal(modalEl);
        let senha = null;
        function confirmar() {
            if (!campoSenha.value) { campoSenha.focus(); return; }
            senha = campoSenha.value;
            modal.hide();
        }
        modalEl.querySelector('[data-resposta="sim"]').addEventListener('click', confirmar);
        modalEl.querySelector('[data-resposta="nao"]').addEventListener('click', () => modal.hide());
        campoSenha.addEventListener('keydown', e => { if (e.key === 'Enter') confirmar(); });
        modalEl.addEventListener('shown.bs.modal', () => campoSenha.focus());
        modalEl.addEventListener('hidden.bs.modal', () => { modalEl.remove(); resolve(senha); }, { once: true });
        modal.show();
    });
}
async function excluirComSenha(url, mensagem) {
    let erro = null;
    while (true) {
        const senha = await pedirSenhaExclusao(mensagem, erro);
        if (senha === null) return false;
        const res = await fetchWithAuth(url, {
            method: 'DELETE',
            body: JSON.stringify({ senha })
        });
        if (!res) return false;
        if (res.ok) return true;
        let dados = {};
        try { dados = await res.json(); } catch (e) { }
        if (res.status === 400 && /senha/i.test(dados.mensagem || '')) {
            erro = dados.mensagem;
            continue;
        }
        throw new Error(dados.mensagem || 'Não foi possível excluir.');
    }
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
    let aguardandoSimCadastro = false; // "cadastrar" sozinho: espera S ou outro pedido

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
                // Ação "pergunta:..." é botão clicável da desambiguação:
                // envia aquela pergunta no chat, sem sair da tela.
                if ((a.url || '').startsWith('pergunta:')) {
                    const btn = document.createElement('button');
                    btn.type = 'button';
                    btn.className = 'btn btn-sm btn-outline-dark';
                    btn.textContent = a.rotulo;
                    btn.addEventListener('click', () => {
                        entrada.value = a.url.slice('pergunta:'.length);
                        enviar();
                    });
                    botoes.appendChild(btn);
                    return;
                }
                const link = document.createElement('a');
                link.className = 'btn btn-sm btn-outline-dark';
                link.href = a.url;
                link.textContent = a.rotulo;
                // Ir para a Recomendação fecha o chat: a tela inicial
                // aparece sem o painel por cima.
                if ((a.url || '').includes('#recomendacao'))
                    link.addEventListener('click', () =>
                        painel.classList.remove('aberto'));
                botoes.appendChild(link);
            });
            el.appendChild(botoes);
        }
        caixa.appendChild(el);
        caixa.scrollTop = caixa.scrollHeight;
        return el;
    }
    // Mensagem do fluxo guiado de cadastro: entra no histórico da
    // sessão para continuar visível ao trocar de tela.
    function bolhaCadastro(texto, doUsuario) {
        const el = bolha(texto, doUsuario);
        historico.push({ cadastro: true, doUsuario: !!doUsuario,
                         pergunta: doUsuario ? texto : '',
                         resposta: doUsuario ? '' : texto });
        salvarSessao();
        return el;
    }
    function salvarSessao() {
        try { sessionStorage.setItem(CHAVE_SESSAO, JSON.stringify(historico)); } catch (e) { }
    }
    function boasVindas() {
        bolha('Olá! Pergunte sobre clientes, veículos, locações, devoluções e vencidas. ' +
              'Para avaliar qualidade e custo-benefício, use a Recomendação de veículo ' +
              'na tela inicial. Para cadastrar um veículo, escreva "cadastrar veículo".',
              false);
    }
    if (historico.length === 0) boasVindas();
    historico.forEach(h => {
        if (h.cadastro) { bolha(h.doUsuario ? h.pergunta : h.resposta, h.doUsuario); return; }
        bolha(h.pergunta, true);
        bolha(h.resposta, false, h.fontes, h.acoes);
    });

    botao.addEventListener('click', () => { painel.classList.add('aberto'); entrada.focus(); });
    painel.querySelector('#sglChatFechar').addEventListener('click', () => painel.classList.remove('aberto'));
    painel.querySelector('#sglChatLimpar').addEventListener('click', () => {
        historico = [];
        cadastro = null;
        sessionStorage.removeItem(CHAVE_SESSAO);
        caixa.innerHTML = '';
        entrada.value = '';
        boasVindas();
        entrada.focus();
    });

    // ── Cadastro guiado de veículo pelo chat ──
    const CAMPOS = [
        { chave: 'marca', rotulo: 'Marca', pergunta: 'Qual é a marca do veículo? (ex.: Fiat)', validar: v => v.trim().length > 0, converter: converterMarca },
        { chave: 'modelo', rotulo: 'Modelo', pergunta: 'Qual é o modelo? (ex.: Mobi)', validar: v => v.trim().length > 0, converter: capitalizarTexto },
        { chave: 'ano', rotulo: 'Ano', pergunta: 'Qual é o ano? (ex.: 2024)',
          validar: v => /^\d{4}$/.test(v) && +v >= 1990 && +v <= 2035, converter: v => parseInt(v) },
        { chave: 'placa', rotulo: 'Placa', pergunta: 'Qual é a placa? (ex.: ABC1D23)',
          validar: v => /^[A-Za-z]{3}-?\d[A-Za-z0-9]\d{2}$/.test(v.trim()),
          converter: v => v.trim().toUpperCase().replace('-', '') },
        { chave: 'cor', rotulo: 'Cor', pergunta: 'Qual é a cor?', validar: v => v.trim().length > 0, converter: capitalizarTexto },
        { chave: 'categoria', rotulo: 'Categoria',
          pergunta: 'Qual é a categoria? Hatch Subcompacto, Hatch Compacto, Sedã Médio, Sedã Grande, Sedã Extra Grande, SUV Compacto, SUV Grande, SUV Compacto 4x4, SUV Grande 4x4, Fora de Estrada, Minivan, Esportivo, Picape Compacta ou Picape',
          validar: v => converterCategoria(v) !== undefined,
          converter: converterCategoria },
        { chave: 'lugares', rotulo: 'Lugares', pergunta: 'Quantos lugares? (ex.: 5)',
          validar: v => /^\d+$/.test(v) && +v >= 1 && +v <= 20, converter: v => parseInt(v) },
        { chave: 'cambio', rotulo: 'Câmbio', pergunta: 'Câmbio Manual ou Automático?',
          validar: v => ['manual', 'automatico'].includes(normalizarBusca(v)),
          converter: v => normalizarBusca(v).startsWith('manual') ? 'Manual' : 'Automatico' },
        { chave: 'motorizacao', rotulo: 'Motorização',
          pergunta: 'Qual é o tipo de motorização? Híbrido, Elétrico ou Combustão',
          validar: v => ['hibrido', 'eletrico', 'combustao'].includes(normalizarBusca(v)),
          converter: v => ({ hibrido: 'Hibrido', eletrico: 'Eletrico', combustao: 'Combustao' })[normalizarBusca(v)] },
        { chave: 'valorDiaria', rotulo: 'Diária (R$)', pergunta: 'Qual é o valor da diária em reais? (ex.: 119,90)',
          validar: v => !isNaN(parseFloat(v.replace(',', '.'))) && parseFloat(v.replace(',', '.')) >= 0,
          converter: v => parseFloat(v.replace(',', '.')) },
        { chave: 'consumoKmLitro', rotulo: 'Consumo (km/l)', pergunta: 'Qual é o consumo em km/l? Para elétrico, pode informar 0. (ex.: 14,5)',
          validar: v => !isNaN(parseFloat(v.replace(',', '.'))) && parseFloat(v.replace(',', '.')) >= 0,
          converter: v => parseFloat(v.replace(',', '.')) }
    ];

    // Atributo capitalizado na exibição e na gravação (Branco, Fiat);
    // modelo com número (HB20) fica em maiúsculas.
    // Marca que é sigla (GWM, BYD, BMW) fica como digitada; nome
    // comum é capitalizado (Fiat, Toyota).
    function converterMarca(texto) {
        const t = String(texto ?? '').trim();
        const siglas = { gwm: 'GWM', byd: 'BYD', bmw: 'BMW', vw: 'VW' };
        if (siglas[t.toLowerCase()]) return siglas[t.toLowerCase()];
        if (/^mercedes-benz$/i.test(t)) return 'Mercedes-Benz';
        return /^[A-Z]{2,5}$/.test(t) ? t : capitalizarTexto(t);
    }
    function capitalizarTexto(texto) {
        const siglas = { gwm: 'GWM', byd: 'BYD', bmw: 'BMW', suv: 'SUV', vw: 'VW' };
        return String(texto ?? '').trim().split(/\s+/).filter(Boolean)
            .map(p => siglas[p.toLowerCase()]
                || (/^mercedes-benz$/i.test(p) ? 'Mercedes-Benz'
                : /\d/.test(p) ? p.toUpperCase()
                : p.charAt(0).toUpperCase() + p.slice(1).toLowerCase()))
            .join(' ');
    }
    // Categoria falada ou escrita vira o valor gravado; "SUV Médio"
    // cai em SUV Grande, sem virar genérico. Econômico/Intermediário
    // antigos são aceitos só como apelido de leitura.
    function converterCategoria(texto) {
        const chave = normalizarBusca(texto).replace(/\s+/g, ' ');
        return ({ 'hatch subcompacto': 'Subcompacto', 'hatch compacto': 'Compacto', 'seda medio': 'Medio', 'seda grande': 'Grande', 'seda extra grande': 'ExtraGrande', 'subcompacto': 'Subcompacto', 'compacto': 'Compacto',
            'medio': 'Medio', 'grande': 'Grande', 'extra grande': 'ExtraGrande',
            'suv compacto': 'SuvCompacto', 'suv grande': 'SuvGrande',
            'suv medio': 'SuvGrande', 'suv': 'SuvCompacto',
            'suv compacto 4x4': 'SuvCompacto4x4', 'suv grande 4x4': 'SuvGrande4x4',
            'utilitario esportivo compacto': 'SuvCompacto',
            'utilitario esportivo grande': 'SuvGrande',
            'utilitario esportivo compacto 4x4': 'SuvCompacto4x4',
            'utilitario esportivo grande 4x4': 'SuvGrande4x4',
            'fora de estrada': 'ForaDeEstrada', 'minivan': 'Minivan',
            'esportivo': 'Esportivo', 'picape compacta': 'PicapeCompacta',
            'picape': 'Picape', 'economico': 'Compacto',
            'intermediario': 'Medio', 'utilitario': 'PicapeCompacta'
        })[chave];
    }
    const ROTULOS_EXIBICAO = { Subcompacto: 'Hatch Subcompacto', Compacto: 'Hatch Compacto',
        Medio: 'Sedã Médio', Grande: 'Sedã Grande', ExtraGrande: 'Sedã Extra Grande',
        SuvCompacto: 'SUV Compacto', SuvGrande: 'SUV Grande',
        SuvCompacto4x4: 'SUV Compacto 4x4', SuvGrande4x4: 'SUV Grande 4x4',
        ForaDeEstrada: 'Fora de Estrada', Minivan: 'Minivan',
        Esportivo: 'Esportivo', PicapeCompacta: 'Picape Compacta',
        Picape: 'Picape', Economico: 'Hatch Compacto', Intermediario: 'Sedã Médio',
        Utilitario: 'Picape Compacta', SUV: 'SUV Compacto',
        Automatico: 'Automático', Hibrido: 'Híbrido',
        Eletrico: 'Elétrico', Combustao: 'Combustão' };
    function exibirValor(valor) { return ROTULOS_EXIBICAO[valor] || valor; }

    function iniciarCadastro() {
        cadastro = { modo: 'escolha', passo: 0, dados: {}, editando: null,
                     aguardandoConfirmacao: false, aguardandoMensagem: false, faltantes: [] };
        const el = bolhaCadastro('Vamos cadastrar um veículo. Como você prefere?\n' +
              'Uma mensagem só: manda todas as informações de uma vez.\n' +
              'Passo a passo: uma pergunta por vez, com "voltar" para corrigir.', false);
        const botoes = document.createElement('div');
        botoes.className = 'mt-2 d-flex flex-wrap gap-2';
        botoes.innerHTML =
            '<button type="button" class="btn btn-sm btn-dark" data-acao="mensagem">Uma mensagem só</button>' +
            '<button type="button" class="btn btn-sm btn-outline-dark" data-acao="passo">Passo a passo</button>' +
            '<button type="button" class="btn btn-sm btn-outline-secondary" data-acao="cancelar">Cancelar</button>';
        el.appendChild(botoes);
        caixa.scrollTop = caixa.scrollHeight;
        botoes.querySelectorAll('button').forEach(btn =>
            btn.addEventListener('click', async () => {
                botoes.remove();
                await responderCadastro(btn.dataset.acao);
            }));
    }

    function iniciarPassoAPasso() {
        cadastro.modo = 'passo';
        cadastro.passo = 0;
        const el = bolhaCadastro('Responda uma pergunta por vez; escreva "voltar" para ' +
              'corrigir a resposta anterior ou "cancelar" para desistir.\n' +
              CAMPOS[0].pergunta, false);
        botoesCadastro(el);
    }

    function iniciarMensagemUnica() {
        cadastro.modo = 'mensagem';
        cadastro.aguardandoMensagem = true;
        const el = bolhaCadastro('Pode mandar tudo em uma mensagem só, com ou sem rótulos. Exemplo:\n' +
              'Fiat, Mobi, 2024, ABC1D23, Branco, Subcompacto, 5 lugares, Manual, ' +
              'Combustão, diária 119,90, consumo 14,5\n' +
              'Se faltar algo ou algum valor estiver inválido, pergunto só esse campo. ' +
              'Escreva "cancelar" para desistir.', false);
        botoesCadastro(el);
    }

    // Leitura local e determinística da mensagem única (nada vai ao
    // modelo): aceita rótulos (marca: Fiat; modelo: Mobi) ou texto
    // livre separado por vírgulas. Devolve os valores crus por campo;
    // validação/conversão são as mesmas do passo a passo.
    function extrairVeiculoMensagem(texto) {
        const bruto = {};
        const rotulos = { marca: 'marca', modelo: 'modelo', ano: 'ano', placa: 'placa',
            cor: 'cor', categoria: 'categoria', lugares: 'lugares', cambio: 'cambio',
            motorizacao: 'motorizacao', diaria: 'valorDiaria', valor: 'valorDiaria',
            preco: 'valorDiaria', consumo: 'consumoKmLitro' };
        // Rótulos com ou sem dois-pontos ("marca: GWM", "marca GWM",
        // "cor preto"): o valor vai até o próximo rótulo, ponto e
        // vírgula ou fim, preservando a vírgula decimal (14,5 não
        // vira 14) e sem duplicar o rótulo no valor ("Marca Marca").
        const padraoRotulo = /(marca|modelo|ano|placa|cor|categoria|lugares|c[aâ]mbio|motoriza[cç][aã]o|di[aá]ria|valor|pre[cç]o|consumo)\b\s*[:=]?\s*/gi;
        const achados = [...texto.matchAll(padraoRotulo)];
        // Modo rotulado só com rótulos de identidade; texto livre
        // com "5 lugares, diária..., consumo..." continua livre.
        const rotulosIdentidade = achados.filter(m =>
            ['marca','modelo','ano','placa','cor','categoria','cambio','motorizacao']
                .includes(normalizarBusca(m[1]))).length;
        if (achados.length >= 3 && rotulosIdentidade >= 2) {
            achados.forEach((m, i) => {
                const chave = rotulos[normalizarBusca(m[1])];
                if (!chave || bruto[chave] !== undefined) return;
                const inicio = m.index + m[0].length;
                const fim = i + 1 < achados.length ? achados[i + 1].index : texto.length;
                let valor = texto.slice(inicio, fim)
                    .split(/[;|\n]/)[0]
                    .replace(/,\s*$/, '').trim();
                // Linguagem natural: "diária de R$ 149,90 e consumo...",
                // "consumo de 13,7 km/l", "motorização a combustão".
                // Número é extraído inteiro, com a vírgula decimal.
                if (['ano','lugares','valorDiaria','consumoKmLitro'].includes(chave)) {
                    const num = valor.match(/\d+(?:[.,]\d+)?/);
                    if (num) valor = num[0];
                } else if (chave === 'motorizacao') {
                    const m = valor.match(/h[ií]brido|el[eé]trico|combust[aã]o/i);
                    if (m) valor = m[0];
                } else if (chave === 'cambio') {
                    const m = valor.match(/manual|autom[aá]tico/i);
                    if (m) valor = m[0];
                } else if (chave === 'cor') {
                    valor = valor.split(/[,\s]+/).filter(Boolean)[0] || valor;
                } else {
                    valor = valor.split(/,\s+(?=\d)/)[0]
                        .replace(/\s+e\s+$/, '').trim();
                }
                // "5 lugares": o número pode vir antes do rótulo.
                if (chave === 'lugares' && !/\d/.test(valor)) {
                    const antes = texto.slice(0, m.index).match(/(\d+)\s*$/);
                    if (antes) valor = antes[1];
                }
                if (valor) bruto[chave] = valor;
            });
            // Marca e modelo sem rótulo no começo ("GWM Haval H6, ano
            // 2025..."): o texto antes do primeiro rótulo é marca +
            // modelo, primeira palavra é a marca.
            if (!bruto.marca && achados.length) {
                const antes = texto.slice(0, achados[0].index)
                    .replace(/[,;|]\s*$/, '').trim();
                let palavrasAntes = antes.split(/\s+/).filter(Boolean)
                    .filter(pal => !['um','uma','de','do','da','veiculo','veículo']
                            .includes(normalizarBusca(pal))
                        && !/^cadastr\w*$/.test(normalizarBusca(pal)));
                const anoAntes = palavrasAntes.find(pal => /^(19|20)\d{2}$/.test(pal));
                if (anoAntes && !bruto.ano) bruto.ano = anoAntes;
                palavrasAntes = palavrasAntes.filter(pal => pal !== anoAntes);
                if (palavrasAntes.length >= 2) {
                    bruto.marca = palavrasAntes[0];
                    if (!bruto.modelo) bruto.modelo = palavrasAntes.slice(1).join(' ');
                } else if (palavrasAntes.length === 1) {
                    bruto.marca = palavrasAntes[0];
                }
            }
            if (!bruto.ano) {
                const anoSolto = texto.match(/\b(19\d{2}|20[0-3]\d)\b/);
                if (anoSolto) bruto.ano = anoSolto[1];
            }
            return bruto;
        }
        let resto = ' ' + texto + ' ';
        const pegar = (regex, chave) => {
            const m = resto.match(regex);
            if (m) { bruto[chave] = (m[1] ?? m[0]).trim(); resto = resto.replace(m[0], ' '); }
        };
        pegar(/[A-Za-z]{3}-?\d[A-Za-z0-9]\d{2}/, 'placa');
        pegar(/\b(19\d{2}|20[0-3]\d)\b/, 'ano');
        pegar(/\b(utilit[aá]rio esportivo (?:compacto|grande)(?: 4x4)?|suv (?:compacto|grande|m[eé]dio)(?: 4x4)?|fora de estrada(?: grande)?|sed[aã] (?:extra grande|m[eé]dio|grande)|hatch (?:subcompacto|compacto)|extra grande|picape compacta|subcompacto|compacto|m[eé]dio|grande|minivan|esportivo|picape|suv|econ[oô]mico|intermedi[aá]rio|utilit[aá]rio)\b/i, 'categoria');
        // Cor pelo nome, antes de sobrar texto: "Preto" não pode ser
        // ignorado nem virar o preço.
        pegar(/\b(preto|branco|prata|cinza|vermelho|azul|verde|amarelo|laranja|marrom|bege|dourado|vinho|roxo|rosa)\b/i, 'cor');
        pegar(/\b(manual|autom[aá]tico)\b/i, 'cambio');
        pegar(/\b(h[ií]brido|el[eé]trico|combust[aã]o)\b/i, 'motorizacao');
        pegar(/(\d+)\s*(?:lugares?|pessoas|assentos)\b/i, 'lugares');
        if (!bruto.lugares) pegar(/leva\s*(\d+)\b/i, 'lugares');
        pegar(/(?:di[aá]ria|valor|pre[cç]o|r\$)\s*(?:[:=]|é|de)?\s*(?:r\$\s*)?(\d+(?:[.,]\d+)?)/i, 'valorDiaria');
        pegar(/consumo\s*(?:[:=]|é|de)?\s*(\d+(?:[.,]\d+)?)/i, 'consumoKmLitro');
        if (!bruto.consumoKmLitro)
            pegar(/(?:faz|roda|consome)\s*(\d+(?:[.,]\d+)?)\s*(?:km\/l|por litro|km por litro)/i, 'consumoKmLitro');
        if (!bruto.consumoKmLitro)
            pegar(/(\d+(?:[.,]\d+)?)\s*km\/l/i, 'consumoKmLitro');
        // Números decimais restantes, na ordem: diária e consumo.
        const decimais = [...resto.matchAll(/\d+[.,]\d+/g)].map(m => m[0]);
        if (!bruto.valorDiaria && decimais.length) bruto.valorDiaria = decimais.shift();
        if (!bruto.consumoKmLitro && decimais.length) bruto.consumoKmLitro = decimais.shift();
        if (!bruto.lugares) pegar(/\b([1-9]|1\d|20)\b/, 'lugares');
        // O que sobrou em texto: marca, modelo e cor. Rótulo solto
        // ("ano", "placa", "cor"...) não é valor: sai dos segmentos.
        const rotulosSoltos = new Set(['marca', 'modelo', 'ano', 'placa', 'cor',
            'categoria', 'lugares', 'cambio', 'motorizacao', 'diaria', 'valor',
            'preco', 'consumo']);
        const ligacoes = new Set(['um','uma','de','do','da','dos','das','e','a','o',
            'com','para','por','litro','pessoas','pessoa','leva','faz','roda',
            'consome','veiculo','carro','novo','nova']);
        const segmentos = resto.split(/[,;|]/)
            .map(t => t.trim().split(/\s+/)
                .filter(palavra => !rotulosSoltos.has(normalizarBusca(palavra))
                    && !ligacoes.has(normalizarBusca(palavra))
                    && !/^cadastr\w*$/.test(normalizarBusca(palavra)))
                .join(' '))
            .filter(t => t && !/^\d+([.,]\d+)?$/.test(t)
                && !/^(km\/l|lugares?|r\$)$/i.test(t));
        if (segmentos.length >= 2 && segmentos[0].split(/\s+/).length === 1) {
            bruto.marca = segmentos[0];
            bruto.modelo = segmentos[1];
            if (!bruto.cor && segmentos.length >= 3)
                bruto.cor = segmentos[segmentos.length - 1];
        } else if (segmentos.length >= 1) {
            // "GWM Haval H6 Teste": primeira palavra é a marca, o
            // restante do segmento é o modelo.
            const palavras = segmentos[0].split(/\s+/).filter(Boolean);
            if (palavras.length >= 2) {
                bruto.marca = palavras[0];
                bruto.modelo = palavras.slice(1).join(' ');
            } else if (palavras.length === 1) {
                bruto.marca = palavras[0];
                if (segmentos.length >= 2) bruto.modelo = segmentos[1];
            }
            if (!bruto.cor && segmentos.length >= 2
                && segmentos[segmentos.length - 1] !== bruto.modelo)
                bruto.cor = segmentos[segmentos.length - 1];
        }
        return bruto;
    }

    function camposFaltantes() {
        return CAMPOS.map((c, i) => i)
            .filter(i => cadastro.dados[CAMPOS[i].chave] === undefined);
    }

    // Unicidade da placa já no passo da placa: consulta a frota e,
    // se já existir, nomeia o veículo e pede outra placa (não espera
    // a confirmação para barrar). Se a consulta falhar, o backend
    // continua validando na gravação.
    async function veiculoComPlaca(placa) {
        try {
            const res = await fetchWithAuth(`${API}/veiculos`);
            if (!res || !res.ok) return null;
            const veiculos = await res.json();
            const alvo = String(placa).toUpperCase().replace('-', '');
            return veiculos.find(v =>
                String(v.placa || '').toUpperCase().replace('-', '') === alvo) || null;
        } catch (e) { return null; }
    }
    function mensagemPlacaDuplicada(existente) {
        return `Essa placa já está cadastrada para o ${capitalizarTexto(existente.marca)} ` +
            `${capitalizarTexto(existente.modelo)} ${existente.ano} ` +
            `(placa ${placaMaiuscula(existente.placa)}). Informe outra placa.`;
    }

    async function processarMensagemUnica(texto) {
        cadastro.aguardandoMensagem = false;
        const bruto = extrairVeiculoMensagem(texto);
        CAMPOS.forEach(campo => {
            const valor = bruto[campo.chave];
            if (valor !== undefined && (!campo.validar || campo.validar(String(valor))))
                cadastro.dados[campo.chave] = campo.converter
                    ? campo.converter(String(valor)) : String(valor).trim();
        });
        if (cadastro.dados.placa) {
            const existente = await veiculoComPlaca(cadastro.dados.placa);
            if (existente) {
                delete cadastro.dados.placa;
                cadastro.faltantes = camposFaltantes();
                bolhaCadastro(mensagemPlacaDuplicada(existente), false);
                cadastro.passo = cadastro.faltantes[0];
                perguntarCampo(cadastro.passo);
                return;
            }
        }
        cadastro.faltantes = camposFaltantes();
        if (cadastro.faltantes.length === 0) { mostrarResumoCadastro(); return; }
        const nomes = cadastro.faltantes.map(i => CAMPOS[i].rotulo).join(', ');
        bolhaCadastro('Recebi a maior parte. Falta confirmar: ' + nomes + '.', false);
        cadastro.passo = cadastro.faltantes[0];
        perguntarCampo(cadastro.passo);
    }

    // Botões Voltar/Cancelar em cada etapa da coleta (o comando
    // digitado "voltar" funciona igual).
    function botoesCadastro(el) {
        if (!cadastro || cadastro.aguardandoConfirmacao) return;
        const botoes = document.createElement('div');
        botoes.className = 'mt-2 d-flex gap-2';
        botoes.innerHTML =
            ((cadastro.modo === 'passo' && cadastro.passo > 0) || cadastro.editando !== null
                ? '<button type="button" class="btn btn-sm btn-outline-dark" data-acao="voltar">Voltar</button>' : '') +
            '<button type="button" class="btn btn-sm btn-outline-secondary" data-acao="cancelar">Cancelar</button>';
        el.appendChild(botoes);
        caixa.scrollTop = caixa.scrollHeight;
        botoes.querySelectorAll('button').forEach(btn =>
            btn.addEventListener('click', async () => {
                botoes.remove();
                await responderCadastro(btn.dataset.acao);
            }));
    }

    function perguntarCampo(indice) {
        const campo = CAMPOS[indice];
        const atual = cadastro.dados[campo.chave];
        const el = bolhaCadastro(campo.pergunta +
            (atual !== undefined ? ` (atual: ${exibirValor(atual)})` : ''), false);
        botoesCadastro(el);
    }

    function mostrarResumoCadastro() {
        cadastro.aguardandoConfirmacao = true;
        cadastro.editando = null;
        const d = cadastro.dados;
        const resumo = CAMPOS.map(c => {
            let valor = exibirValor(d[c.chave]);
            if (c.chave === 'valorDiaria') valor = moeda(d[c.chave]);
            if (c.chave === 'lugares') valor = plural(d[c.chave], 'lugar', 'lugares');
            if (c.chave === 'consumoKmLitro')
                valor = d.motorizacao === 'Eletrico'
                    ? 'não se aplica (veículo elétrico)'
                    : Number(d[c.chave]).toLocaleString('pt-BR',
                        { minimumFractionDigits: 1, maximumFractionDigits: 1 }) + ' km/l';
            return `${c.rotulo}: ${valor}`;
        }).join('\n');
        const el = bolhaCadastro('Confira os dados do veículo:\n' + resumo +
            '\nNada foi gravado ainda: confirme para salvar ou edite algum campo.', false);
        const botoes = document.createElement('div');
        botoes.className = 'mt-2 d-flex flex-wrap gap-2';
        botoes.innerHTML = '<button type="button" class="btn btn-sm btn-dark">Confirmar cadastro</button>' +
                           '<button type="button" class="btn btn-sm btn-outline-dark">Editar</button>' +
                           '<button type="button" class="btn btn-sm btn-outline-secondary">Cancelar</button>';
        el.appendChild(botoes);
        caixa.scrollTop = caixa.scrollHeight;
        const [btnConfirmar, btnEditar, btnCancelar] = botoes.querySelectorAll('button');
        btnCancelar.addEventListener('click', () => {
            botoes.remove(); cadastro = null;
            bolhaCadastro('Cadastro cancelado. Nada foi gravado.', false);
        });
        btnEditar.addEventListener('click', () => { botoes.remove(); escolherCampoEditar(); });
        btnConfirmar.addEventListener('click', async () => {
            botoes.remove();
            await salvarCadastro();
        });
    }

    function escolherCampoEditar() {
        cadastro.aguardandoConfirmacao = false;
        const el = bolhaCadastro('Qual campo você quer editar?', false);
        const botoes = document.createElement('div');
        botoes.className = 'mt-2 d-flex flex-wrap gap-2';
        CAMPOS.forEach((c, i) => {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'btn btn-sm btn-outline-dark';
            btn.textContent = c.rotulo;
            btn.addEventListener('click', () => {
                botoes.remove();
                cadastro.editando = i;
                perguntarCampo(i);
            });
            botoes.appendChild(btn);
        });
        const btnVoltar = document.createElement('button');
        btnVoltar.type = 'button';
        btnVoltar.className = 'btn btn-sm btn-outline-secondary';
        btnVoltar.textContent = 'Voltar ao resumo';
        btnVoltar.addEventListener('click', () => { botoes.remove(); mostrarResumoCadastro(); });
        botoes.appendChild(btnVoltar);
        el.appendChild(botoes);
        caixa.scrollTop = caixa.scrollHeight;
    }

    async function salvarCadastro() {
        const dados = cadastro.dados;
        cadastro = null;
        try {
            const res = await fetchWithAuth(`${API}/veiculos`, {
                method: 'POST', body: JSON.stringify(dados)
            });
            if (res && res.ok) {
                const v = await res.json();
                const el = bolhaCadastro(`Veículo cadastrado: ${v.marca} ${v.modelo} ${v.ano}, placa ${v.placa}, ` +
                      `status ${capitalizarTexto(v.status)}. Ele já aparece na tela de veículos.`, false);
                const botoes = document.createElement('div');
                botoes.className = 'mt-2 d-flex flex-wrap gap-2';
                botoes.innerHTML = '<button type="button" class="btn btn-sm btn-dark">Novo cadastro</button>';
                el.appendChild(botoes);
                caixa.scrollTop = caixa.scrollHeight;
                botoes.querySelector('button').addEventListener('click', () => {
                    botoes.remove();
                    iniciarCadastro();
                });
            } else {
                let mensagem = 'Não foi possível cadastrar o veículo.';
                try { const erro = await res.json(); if (erro.mensagem) mensagem = erro.mensagem; } catch (e) { }
                bolhaCadastro(mensagem + ' Confira os dados e tente de novo com "cadastrar veículo".', false);
            }
        } catch (e) {
            bolhaCadastro('Não foi possível cadastrar o veículo agora. Tente novamente.', false);
        }
    }

    async function responderCadastro(texto) {
        const comando = normalizarBusca(texto);
        if (comando === 'cancelar') {
            cadastro = null;
            bolhaCadastro('Cadastro cancelado. Nada foi gravado.', false);
            return;
        }
        if (cadastro.modo === 'escolha') {
            if (['mensagem', 'uma mensagem', 'uma mensagem so', '1'].includes(comando))
                iniciarMensagemUnica();
            else if (['passo', 'passo a passo', '2'].includes(comando))
                iniciarPassoAPasso();
            else
                bolhaCadastro('Escolha "Uma mensagem só" ou "Passo a passo" nos botões acima, ' +
                      'ou escreva "cancelar".', false);
            return;
        }
        if (cadastro.aguardandoMensagem) {
            await processarMensagemUnica(texto);
            return;
        }
        if (comando === 'voltar') {
            if (cadastro.aguardandoConfirmacao) {
                cadastro.aguardandoConfirmacao = false;
                cadastro.passo = CAMPOS.length - 1;
                perguntarCampo(cadastro.passo);
            } else if (cadastro.editando !== null) {
                mostrarResumoCadastro();
            } else if (cadastro.modo === 'mensagem') {
                const el = bolhaCadastro('Nesse modo não dá para voltar campo a campo; ' +
                      'no resumo você pode editar qualquer campo. ' +
                      CAMPOS[cadastro.passo].pergunta, false);
                botoesCadastro(el);
            } else if (cadastro.passo > 0) {
                cadastro.passo--;
                perguntarCampo(cadastro.passo);
            } else {
                const el = bolhaCadastro('Você já está na primeira pergunta. ' + CAMPOS[0].pergunta, false);
                botoesCadastro(el);
            }
            return;
        }
        if (cadastro.aguardandoConfirmacao) {
            if (['confirmar', 'confirmar cadastro', 'sim', 's', 'salvar'].includes(comando)) {
                await salvarCadastro();
            } else if (comando === 'editar') {
                escolherCampoEditar();
            } else {
                bolhaCadastro('Use os botões do resumo, ou escreva "confirmar", "editar" ou "cancelar".', false);
                mostrarResumoCadastro();
            }
            return;
        }
        const indice = cadastro.editando !== null ? cadastro.editando : cadastro.passo;
        const campo = CAMPOS[indice];
        // "editar <campo>" digitado também abre a edição daquele campo.
        if (cadastro.editando === null && comando.startsWith('editar ')) {
            const alvo = CAMPOS.findIndex(c => normalizarBusca(c.rotulo) === comando.slice(7));
            if (alvo >= 0 && cadastro.dados[CAMPOS[alvo].chave] !== undefined) {
                cadastro.editando = alvo;
                perguntarCampo(alvo);
                return;
            }
        }
        if (campo.validar && !campo.validar(texto)) {
            const el = bolhaCadastro('Valor inválido para ' + campo.rotulo + '. ' + campo.pergunta, false);
            botoesCadastro(el);
            return;
        }
        const valorConvertido = campo.converter ? campo.converter(texto) : texto.trim();
        if (campo.chave === 'placa') {
            const existente = await veiculoComPlaca(valorConvertido);
            if (existente) {
                const el = bolhaCadastro(mensagemPlacaDuplicada(existente) +
                    ' ' + campo.pergunta, false);
                botoesCadastro(el);
                return;
            }
        }
        cadastro.dados[campo.chave] = valorConvertido;
        cadastro.faltantes = camposFaltantes();
        if (cadastro.editando !== null) {
            cadastro.editando = null;
            if (cadastro.faltantes.length === 0) { mostrarResumoCadastro(); return; }
            cadastro.passo = cadastro.faltantes[0];
            perguntarCampo(cadastro.passo);
            return;
        }
        if (cadastro.modo === 'mensagem') {
            if (cadastro.faltantes.length === 0) { mostrarResumoCadastro(); return; }
            cadastro.passo = cadastro.faltantes[0];
            perguntarCampo(cadastro.passo);
            return;
        }
        cadastro.passo++;
        if (cadastro.passo < CAMPOS.length) {
            perguntarCampo(cadastro.passo);
            return;
        }
        mostrarResumoCadastro();
    }

    // Qualquer forma da palavra cadastro vale como cadastrar:
    // cadastro, cadastra, cadastrando, cadastrado, cadastrei,
    // cadastramos, cadastros, com ou sem acento e erro leve de
    // digitação (cadatro, cadasto, cadastar). Consulta com
    // cadastrado(s) como adjetivo ("funcionários cadastrados",
    // "quantos veículos cadastrados") continua sendo consulta.
    function ehFormaCadastro(palavra) {
        const p = normalizarBusca(palavra);
        return /^cadastr\w*$/.test(p)
            || /^(cadatro|cadasto|cadastar|cadastara|cadastrao|cadastros?)$/.test(p);
    }
    function palavrasCadastro(texto) {
        return normalizarBusca(texto).split(' ').filter(Boolean)
            .filter(ehFormaCadastro);
    }
    function ehConsultaCadastro(texto) {
        const q = ' ' + normalizarBusca(texto) + ' ';
        return /\b(quantos|quantas|quais|lista|listar|mostrar|mostra|ver|existem|tem)\b/.test(q)
            || /\b(clientes|funcionarios|usuarios|veiculos|carros) cadastrad\w*\b/.test(q)
            || /\bcadastrad\w* (no|na|nos|nas) (sistema|tela)\b/.test(q);
    }

    async function enviar() {
        const texto = entrada.value.trim();
        if (!texto) return;
        entrada.value = '';
        if (aguardandoSimCadastro && !cadastro) {
            aguardandoSimCadastro = false;
            if (/^s(im)?[.!]?$/i.test(texto)) {
                bolhaCadastro(texto, true);
                iniciarCadastro();
                return;
            }
            // Outra resposta é pedido novo: segue o fluxo normal.
        }
        if (['limpar', 'limpar chat', 'limpa', 'apagar conversa'].includes(normalizarBusca(texto))) {
            painel.querySelector('#sglChatLimpar').click();
            return;
        }
        const formasCadastro = palavrasCadastro(texto);
        const temFormaCadastro = formasCadastro.length > 0;
        const consultaCadastro = temFormaCadastro && ehConsultaCadastro(texto);
        const qNorm = normalizarBusca(texto);
        if (!cadastro && temFormaCadastro && !consultaCadastro
                && /^(novo|outro|outra|nova) \w+$/.test(qNorm)) {
            bolhaCadastro(texto, true);
            iniciarCadastro();
            return;
        }
        if (!cadastro && temFormaCadastro && !consultaCadastro
                && qNorm.split(' ').filter(Boolean).length <= 3
                && !/(cliente|funcionario|usuario|veiculo|carro)/.test(qNorm)) {
            bolha(texto, true);
            aguardandoSimCadastro = true;
            bolha('Você deseja cadastrar um veículo? Se sim, digite S. ' +
                  'Se não, digite o que deseja.', false);
            return;
        }
        if (!cadastro && !consultaCadastro
                && ((temFormaCadastro
                        && (/(cliente|funcionario|usuario)/.test(qNorm)
                            || (/(cpf|mora na|mora em|endereco)/.test(qNorm)
                                && !/(veiculo|carro)/.test(qNorm))))
                    || /(adicion|inclu|registr|novo|nova)\w*\s+(um\s+|uma\s+)?(cliente|funcion[aá]rio|usu[aá]rio)/i.test(texto))) {
            bolha(texto, true);
            const ehFuncionario = /(funcionario|usuario)/.test(qNorm);
            bolha(ehFuncionario
                ? 'Pelo chat eu só cadastro veículo. Funcionário é cadastrado na tela de Funcionários, com a sua confirmação.'
                : 'Pelo chat eu só cadastro veículo. Cliente é cadastrado na tela de Clientes, com a sua confirmação.',
                false);
            return;
        }
        const temDadosVeiculo = /[A-Za-z]{3}-?\d[A-Za-z0-9]\d{2}/.test(texto)
            && /(19\d{2}|20[0-3]\d)/.test(texto);
        // Dados de veículo soltos, sem verbo ("GWM, Haval H6, 2027,
        // XYZ9A87, Preto, SUV Médio, 5 lugares..."): é cadastro.
        const dadosSoltos = temDadosVeiculo
            && /(lugares|diaria|consumo|preco|valor|suv|hatch|seda|picape|manual|automatico|hibrido|eletrico|combustao)/.test(qNorm)
            && !/(quem|qual|quais|quantos|onde|esta com)/.test(qNorm);
        const ehCadastro = !!cadastro
            || dadosSoltos
            || (!consultaCadastro && temFormaCadastro
                && (/(veiculo|carro)/.test(qNorm) || temDadosVeiculo))
            || /(adicion|inclu|registr|novo|nova).{0,20}(ve[ií]culo|carro)/i.test(texto);
        if (ehCadastro) bolhaCadastro(texto, true); else bolha(texto, true);

        if (cadastro) { await responderCadastro(texto); return; }
        if (ehCadastro) {
            // Dados já na primeira mensagem (placa e ano, ou vários
            // campos separados): aproveita e vai ao resumo ou pergunta
            // só o que falta, sem descartar pedindo o modo.
            const temDados = temDadosVeiculo;
            if (temDados) {
                cadastro = { modo: 'mensagem', passo: 0, dados: {}, editando: null,
                             aguardandoConfirmacao: false, aguardandoMensagem: true,
                             faltantes: [] };
                await processarMensagemUnica(texto
                    .replace(/^(quero\s+|vou\s+|preciso\s+)?(cadastr\w*|cadatro|cadasto|cadastar|adicion\w*|inclu\w*|registr\w*|novo|nova)\s+(um\s+|uma\s+)?(ve[ií]culo|carro)?\s*[:,-]?\s*/i, ''));
                return;
            }
            iniciarCadastro();
            return;
        }

        const aguardando = bolha('Consultando...', false);
        try {
            const res = await fetchWithAuth(`${API}/ia/chat`, {
                method: 'POST',
                body: JSON.stringify({
                    pergunta: texto,
                    historico: historico.filter(h => !h.cadastro).slice(-10)
                        .map(h => ({ pergunta: h.pergunta, resposta: h.resposta }))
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
