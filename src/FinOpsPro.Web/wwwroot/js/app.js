/* FinOps Pro — SPA em JavaScript puro que consome a API própria (FinOpsPro.Api). */
(() => {
  'use strict';

  const cfg = window.FINOPS_CONFIG || {};
  const API = typeof cfg.apiBaseUrl === 'string' ? cfg.apiBaseUrl.replace(/\/$/, '') : 'http://localhost:5100';
  const $ = (s, el = document) => el.querySelector(s);
  const $$ = (s, el = document) => Array.from(el.querySelectorAll(s));
  const main = $('#conteudo');

  // ---------------- Sessão ----------------
  const store = {
    get(k) { try { return JSON.parse(localStorage.getItem(k)); } catch { return null; } },
    set(k, v) { try { localStorage.setItem(k, JSON.stringify(v)); } catch { /* modo privado */ } },
    del(k) { try { localStorage.removeItem(k); } catch { /* ignore */ } }
  };
  let sessao = store.get('finops.sessao');
  if (sessao && new Date(sessao.expiraEmUtc) < new Date()) { sessao = null; store.del('finops.sessao'); }

  const tem = p => !!sessao && sessao.usuario.perfis.includes(p);
  const eu = () => sessao ? sessao.usuario.id : 0;

  function sair(redirecionar = true) {
    sessao = null;
    store.del('finops.sessao');
    if (redirecionar) location.hash = '#/login';
  }

  // ---------------- Formatação ----------------
  const esc = v => String(v ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const brl = v => v == null ? '—' : Number(v).toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' });
  const num = (v, d = 2) => v == null ? '—' : Number(v).toLocaleString('pt-BR', { minimumFractionDigits: d, maximumFractionDigits: d });
  const data = s => { if (!s) return '—'; const [y, m, d] = String(s).slice(0, 10).split('-'); return `${d}/${m}/${y}`; };
  const dataHora = s => { if (!s) return '—'; const t = /Z|[+-]\d\d:\d\d$/.test(s) ? s : s + 'Z'; return new Date(t).toLocaleString('pt-BR'); };
  const hojeIso = () => { const d = new Date(); d.setMinutes(d.getMinutes() - d.getTimezoneOffset()); return d.toISOString().slice(0, 10); };
  const rotuloStatus = { Prestado: 'Prestado', Finalizada: 'Finalizada', Liquidado: 'Liquidado' };
  const rotuloTipo = { Adiantamento: 'Adiantamento', Reembolso: 'Reembolso', Devolucao: 'Devolução' };
  const badge = s => `<span class="badge st-${esc(s)}">${esc(rotuloStatus[s] || s)}</span>`;
  const rotuloRegra = {
    MesmaData: 'PTAX da própria data',
    DiaUtilAnterior: 'Dia útil anterior',
    Manual: 'Cotação manual',
    MoedaNacional: 'Moeda nacional'
  };

  // ---------------- API ----------------
  class ApiErro extends Error {
    constructor(status, titulo, detalhe, regra) {
      super(detalhe || titulo);
      this.status = status; this.titulo = titulo; this.detalhe = detalhe; this.regra = regra;
    }
  }

  async function api(caminho, { method = 'GET', body } = {}) {
    const headers = { Accept: 'application/json' };
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    if (sessao) headers.Authorization = 'Bearer ' + sessao.token;

    let resp;
    try {
      resp = await fetch(API + caminho, { method, headers, body: body !== undefined ? JSON.stringify(body) : undefined });
    } catch {
      throw new ApiErro(0, 'Sem conexão com a API', `Não foi possível acessar ${API}. Verifique se a API está rodando.`);
    }
    if (resp.status === 204) return null;

    const tipo = resp.headers.get('content-type') || '';
    const corpo = tipo.includes('json') ? await resp.json().catch(() => null) : null;

    if (!resp.ok) {
      if (resp.status === 401 && sessao && !caminho.startsWith('/api/auth/login')) {
        sair(false);
        toast('Sua sessão expirou. Entre novamente.', 'erro');
        setTimeout(() => { location.hash = '#/login'; }, 50);
      }
      const erros = corpo && corpo.errors ? Object.values(corpo.errors).flat() : null;
      throw new ApiErro(resp.status, (corpo && corpo.title) || `Erro ${resp.status}`,
        erros ? erros.join(' ') : ((corpo && corpo.detail) || resp.statusText), corpo && corpo.regra);
    }
    return corpo;
  }

  // ---------------- Estados de interface ----------------
  const carregando = (msg = 'Carregando…') =>
    `<div class="estado"><div class="spinner" aria-hidden="true"></div><span>${esc(msg)}</span></div>`;
  const vazio = (msg, extra = '') =>
    `<div class="estado"><span style="font-size:2rem" aria-hidden="true">🗂️</span><span>${esc(msg)}</span>${extra}</div>`;
  const erroHtml = e => `
    <div class="alerta erro" role="alert">
      <strong>${esc(e.titulo || 'Erro')}</strong>
      <div>${esc(e.detalhe || e.message || '')}</div>
      ${e.regra ? `<span class="regra">regra: ${esc(e.regra)}</span>` : ''}
      ${e.status === 503 ? '<div class="pequeno-txt">Falha tratada: o serviço externo está indisponível. Tente novamente em instantes (o financeiro pode registrar cotação manual).</div>' : ''}
    </div>`;

  function toast(msg, tipo = '') {
    const el = document.createElement('div');
    el.className = `toast ${tipo}`;
    el.textContent = msg;
    $('#toasts').appendChild(el);
    setTimeout(() => el.remove(), 4500);
  }

  /** Executa uma ação com o botão em estado de carregamento. Retorna [ok, resultado]. */
  async function executar(btn, fn, { sucesso, alvoErro } = {}) {
    const original = btn ? btn.innerHTML : '';
    if (btn) { btn.disabled = true; btn.innerHTML = 'Processando…'; }
    if (alvoErro) alvoErro.innerHTML = '';
    try {
      const r = await fn();
      if (sucesso) toast(sucesso, 'ok');
      return [true, r];
    } catch (e) {
      if (alvoErro) { alvoErro.innerHTML = erroHtml(e); alvoErro.scrollIntoView({ block: 'nearest', behavior: 'smooth' }); }
      else toast(e.detalhe || e.message, 'erro');
      return [false, e];
    } finally {
      if (btn && btn.isConnected) { btn.disabled = false; btn.innerHTML = original; }
    }
  }

  const valoresForm = form => Object.fromEntries(new FormData(form).entries());
  const nulo = v => (v === '' || v == null ? null : v);

  // ---------------- Menu e topo ----------------
  function renderMenu(hash) {
    const itens = [];
    if (sessao) {
      itens.push(['#/painel', '🏠', 'Painel']);
      itens.push(['#/adiantamentos', '💵', 'Adiantamentos']);
      itens.push(['#/prestacoes', '🧾', 'Prestações de contas']);
      if (tem('Financeiro')) itens.push(['#/pagamentos', '📅', 'Pagamentos e vencimentos']);
      itens.push(['#/categorias', '🏷️', 'Categorias e políticas']);
    }
    itens.push(['#/cotacoes', '💱', 'Cotação PTAX']);
    if (!sessao) itens.push(['#/login', '🔑', 'Entrar']);

    $('#menu').innerHTML = `<div class="secao">Menu</div>` + itens.map(([h, i, t]) =>
      `<a href="${h}" class="${hash.startsWith(h) ? 'ativo' : ''}" ${hash.startsWith(h) ? 'aria-current="page"' : ''}><span aria-hidden="true">${i}</span>${t}</a>`).join('');
  }

  function renderUsuario() {
    const box = $('#usuarioBox');
    if (!sessao) { box.innerHTML = ''; return; }
    const u = sessao.usuario;
    box.innerHTML = `
      <span class="nome">${esc(u.nome)}</span>
      <span class="perfis">${u.perfis.map(p => `<span class="chip">${esc(p)}</span>`).join('')}</span>
      <button class="btn sec pequeno" id="btnSair" type="button">Sair</button>`;
    $('#btnSair').onclick = () => { sair(); toast('Você saiu.'); };
  }

  const menuBtn = $('#menuBtn');
  function fecharMenu() { $('#menu').classList.remove('aberto'); menuBtn.setAttribute('aria-expanded', 'false'); }
  menuBtn.onclick = () => {
    const aberto = $('#menu').classList.toggle('aberto');
    menuBtn.setAttribute('aria-expanded', String(aberto));
  };

  // ---------------- Roteador ----------------
  const rotas = [
    { padrao: /^#\/login$/, view: vLogin, publica: true },
    { padrao: /^#\/cotacoes$/, view: vCotacoes, publica: true },
    { padrao: /^#\/painel$/, view: vPainel },
    { padrao: /^#\/adiantamentos$/, view: vAdiantamentos },
    { padrao: /^#\/prestacoes$/, view: vPrestacoes },
    { padrao: /^#\/prestacoes\/(\d+)$/, view: vPrestacao },
    { padrao: /^#\/prestacoes\/(\d+)\/relatorio$/, view: vRelatorio },
    { padrao: /^#\/categorias$/, view: vCategorias },
    { padrao: /^#\/pagamentos$/, view: vPagamentos, perfil: 'Financeiro' }
  ];

  async function navegar() {
    const hash = location.hash || (sessao ? '#/painel' : '#/login');
    const rota = rotas.find(r => r.padrao.test(hash));
    if (!rota) { location.hash = sessao ? '#/painel' : '#/login'; return; }
    if (!rota.publica && !sessao) { location.hash = '#/login'; return; }

    renderMenu(hash); renderUsuario(); fecharMenu();
    if (rota.perfil && !tem(rota.perfil)) {
      main.innerHTML = erroHtml({ titulo: 'Acesso negado', detalhe: `Esta tela é exclusiva do perfil ${rota.perfil}.` });
      return;
    }
    const params = hash.match(rota.padrao).slice(1);
    main.innerHTML = carregando();
    try { await rota.view(...params); }
    catch (e) { main.innerHTML = erroHtml(e); }
    main.focus({ preventScroll: true });
    window.scrollTo(0, 0);
  }
  window.addEventListener('hashchange', navegar);

  function abas(container, opcoes, ativa, aoTrocar) {
    container.innerHTML = `<div class="abas" role="tablist">${opcoes.map(([v, t]) =>
      `<button role="tab" type="button" data-v="${v}" aria-selected="${v === ativa}">${esc(t)}</button>`).join('')}</div>`;
    $$('button', container).forEach(b => b.onclick = () => {
      $$('button', container).forEach(x => x.setAttribute('aria-selected', String(x === b)));
      aoTrocar(b.dataset.v);
    });
  }

  // =====================================================================
  // LOGIN
  // =====================================================================
  function vLogin() {
    if (sessao) { location.hash = '#/painel'; return; }
    const demos = [
      ['ana@finops.local', 'Ana Souza', 'Solicitante'],
      ['bruno@finops.local', 'Bruno Lima', 'Aprovador'],
      ['carla@finops.local', 'Carla Mendes', 'Financeiro'],
      ['diego@finops.local', 'Diego Ramos', 'Solicitante + Aprovador']
    ];
    main.innerHTML = `
      <div class="login">
        <div class="cartao">
          <h1>Entrar no FinOps Pro</h1>
          <p class="pequeno-txt">Despesas multimoeda, adiantamentos e prestações de contas com câmbio PTAX do Banco Central.</p>
          <div id="loginErro"></div>
          <form id="fLogin" novalidate>
            <div class="campos">
              <div class="campo largo"><label for="email">E-mail</label><input id="email" name="email" type="email" required autocomplete="username"></div>
              <div class="campo largo"><label for="senha">Senha</label><input id="senha" name="senha" type="password" required minlength="6" autocomplete="current-password"></div>
            </div>
            <div class="acoes" style="margin-top:1rem">
              <button class="btn" type="submit">Entrar</button>
              <a class="btn sec" href="#/cotacoes">Consultar cotação (sem login)</a>
            </div>
          </form>
        </div>
        <div class="cartao">
          <h2>Usuários de demonstração</h2>
          <p class="pequeno-txt">Senha de todos: <span class="mono">Demo@2026</span>. Clique para preencher.</p>
          <div class="demo-users">
            ${demos.map(([e, n, p]) => `<button type="button" class="btn sec" data-email="${e}">${esc(n)}<small>${esc(p)}</small></button>`).join('')}
          </div>
        </div>
      </div>`;

    $$('.demo-users button').forEach(b => b.onclick = () => {
      $('#email').value = b.dataset.email; $('#senha').value = 'Demo@2026'; $('#senha').focus();
    });

    $('#fLogin').onsubmit = async ev => {
      ev.preventDefault();
      const f = ev.target;
      if (!f.reportValidity()) return;
      const [ok, r] = await executar($('button[type=submit]', f),
        () => api('/api/auth/login', { method: 'POST', body: { email: f.email.value, senha: f.senha.value } }),
        { alvoErro: $('#loginErro') });
      if (!ok) return;
      sessao = r;
      store.set('finops.sessao', r);
      toast(`Bem-vindo(a), ${r.usuario.nome}!`, 'ok');
      location.hash = '#/painel';
    };
  }

  // =====================================================================
  // COTAÇÃO PTAX (pública)
  // =====================================================================
  function cotacaoHtml(c) {
    const aviso = c.regra === 'DiaUtilAnterior';
    return `
      <div class="cotacao-box" aria-live="polite">
        <div class="pequeno-txt">${esc(c.moeda)} → BRL · taxa aplicada (PTAX venda)</div>
        <div class="taxa">R$ ${num(c.taxa, 4)}</div>
        ${c.valorConvertidoBrl != null ? `<div>${num(c.valorOriginal)} ${esc(c.moeda)} = <strong>${brl(c.valorConvertidoBrl)}</strong></div>` : ''}
        <dl>
          <dt>Data pedida</dt><dd>${data(c.dataSolicitada)}</dd>
          <dt>Data da taxa</dt><dd><strong>${data(c.dataCotacao)}</strong></dd>
          <dt>Regra</dt><dd>${badge(aviso ? 'Fora' : 'Aprovado').replace(/>[^<]*</, `>${esc(rotuloRegra[c.regra] || c.regra)}<`)}</dd>
          <dt>Detalhe</dt><dd>${esc(c.descricaoRegra)}</dd>
          <dt>Fonte</dt><dd>${esc(c.fonte)}${c.consultadoEmUtc ? ` · consultado em ${dataHora(c.consultadoEmUtc)}` : ''}</dd>
          ${c.tipoBoletim ? `<dt>Boletim</dt><dd>${esc(c.tipoBoletim)}</dd>` : ''}
        </dl>
      </div>`;
  }

  async function vCotacoes() {
    const [moedas, feriados, politicas] = await Promise.all([
      api('/api/publico/moedas'),
      api('/api/publico/feriados').catch(() => []),
      api('/api/publico/politicas').catch(() => [])
    ]);
    const estrangeiras = moedas.filter(m => m.codigo !== 'BRL');
    main.innerHTML = `
      <div class="cabecalho"><div><h1>Cotação PTAX</h1>
        <p>Consulta pública ao Banco Central. Sábados, domingos e feriados usam a PTAX do dia útil anterior.</p></div></div>
      <div class="grade grade-2">
        <div class="cartao">
          <form id="fCot" novalidate>
            <div class="campos">
              <div class="campo"><label for="cMoeda">Moeda</label>
                <select id="cMoeda" name="moeda">${estrangeiras.map(m => `<option value="${m.codigo}">${m.codigo} — ${esc(m.nome)}</option>`).join('')}
                  <option value="XYZ">XYZ — (inválida, para testar erro)</option></select></div>
              <div class="campo"><label for="cData">Data</label><input id="cData" name="data" type="date" value="2026-11-15" max="${hojeIso()}" required></div>
              <div class="campo"><label for="cValor">Valor a converter <span class="dica">(opcional)</span></label><input id="cValor" name="valor" type="number" min="0.01" step="0.01" placeholder="Ex.: 780,00"></div>
            </div>
            <div class="acoes" style="margin-top:1rem"><button class="btn" type="submit">Consultar PTAX</button></div>
          </form>
          <div id="cRes" style="margin-top:1rem">${vazio('Escolha moeda e data. Dica: 15/11/2026 é domingo e feriado.')}</div>
        </div>
        <div class="cartao">
          <h2>Feriados ${new Date().getFullYear()} (sem PTAX)</h2>
          ${feriados.length ? `<div class="tabela-wrap"><table><thead><tr><th>Data</th><th>Dia</th><th>Feriado</th></tr></thead><tbody>
            ${feriados.map(f => `<tr><td>${data(f.data)}</td><td>${esc(f.diaSemana)}</td><td>${esc(f.nome)}</td></tr>`).join('')}</tbody></table></div>` : vazio('Nenhum feriado cadastrado para o ano.')}
          <h2 style="margin-top:1rem">Política de despesas</h2>
          ${politicas.length ? `<div class="tabela-wrap"><table><thead><tr><th>Categoria</th><th class="num">Limite/item</th><th class="num">Comprovante acima de</th></tr></thead><tbody>
            ${politicas.map(p => `<tr><td>${esc(p.categoria)}</td><td class="num">${brl(p.limitePorItemBrl)}</td><td class="num">${brl(p.comprovanteObrigatorioAcimaBrl)}</td></tr>`).join('')}</tbody></table></div>` : vazio('Sem políticas.')}
        </div>
      </div>`;

    $('#fCot').onsubmit = async ev => {
      ev.preventDefault();
      const v = valoresForm(ev.target);
      const res = $('#cRes');
      res.innerHTML = carregando('Consultando o Banco Central…');
      const qs = new URLSearchParams({ data: v.data });
      if (v.valor) qs.set('valor', v.valor);
      try {
        const c = await api(`/api/publico/cotacoes/${encodeURIComponent(v.moeda)}?${qs}`);
        res.innerHTML = cotacaoHtml(c);
      } catch (e) { res.innerHTML = erroHtml(e); }
    };
  }

  // =====================================================================
  // PAINEL
  // =====================================================================
  async function vPainel() {
    const p = await api('/api/painel');
    const kpi = (valor, rotulo, link, alerta = false) =>
      `<a class="cartao kpi ${alerta && valor > 0 ? 'alerta' : ''}" href="${link}" style="text-decoration:none;color:inherit">
         <span class="valor">${valor}</span><span class="rotulo">${esc(rotulo)}</span></a>`;
    const cards = [];
    if (tem('Solicitante')) {
      cards.push(kpi(p.adiantamentosAbertos, 'Meus adiantamentos em aberto', '#/adiantamentos'));
      cards.push(kpi(p.adiantamentosVencidos, 'Prestações vencidas', '#/adiantamentos', true));
      cards.push(kpi(p.prestacoesRascunho, 'Prestações em rascunho/rejeitadas', '#/prestacoes'));
    }
    if (tem('Aprovador')) cards.push(kpi(p.aprovacoesPendentes, 'Aguardando minha aprovação', '#/prestacoes'));
    if (tem('Financeiro')) {
      cards.push(kpi(p.adiantamentosParaPagar, 'Adiantamentos para pagar', '#/adiantamentos'));
      cards.push(kpi(p.prestacoesParaFinalizar, 'Prestações para finalizar', '#/prestacoes'));
    }
    cards.push(kpi(p.pagamentosPendentes, 'Pagamentos pendentes', tem('Financeiro') ? '#/pagamentos' : '#/prestacoes'));
    cards.push(kpi(p.pagamentosVencidos, 'Pagamentos vencidos', tem('Financeiro') ? '#/pagamentos' : '#/prestacoes', true));

    main.innerHTML = `
      <div class="cabecalho"><div><h1>Olá, ${esc(sessao.usuario.nome.split(' ')[0])}</h1>
        <p>${esc(sessao.usuario.departamento)} · ${sessao.usuario.perfis.map(esc).join(', ')}</p></div>
        <div class="acoes">
          ${tem('Solicitante') ? '<a class="btn" href="#/prestacoes">Nova prestação</a><a class="btn sec" href="#/adiantamentos">Pedir adiantamento</a>' : ''}
          <a class="btn sec" href="#/cotacoes">Cotação PTAX</a>
        </div></div>
      <div class="grade grade-4">${cards.join('')}</div>
      <div class="cartao"><h2>Próximos vencimentos</h2>
        ${p.proximosVencimentos.length ? tabelaPagamentos(p.proximosVencimentos, false) : vazio('Nenhum pagamento pendente.')}
      </div>`;
  }

  // =====================================================================
  // ADIANTAMENTOS
  // =====================================================================
  async function vAdiantamentos() {
    const opcoes = [];
    if (tem('Solicitante')) opcoes.push(['meus', 'Meus']);
    if (tem('Aprovador') || tem('Financeiro')) opcoes.push(['pendentes', 'Pendentes para mim'], ['todos', 'Todos']);
    const cad = tem('Solicitante') ? await api('/api/cadastros') : null;

    main.innerHTML = `
      <div class="cabecalho"><div><h1>Adiantamentos</h1>
        <p>Solicitado → Aprovado (aprovador) → Pago com PTAX da data (financeiro) → Prestado.</p></div></div>
      ${cad ? formAdiantamentoHtml(cad) : ''}
      <div class="cartao"><div id="abasAdt"></div><div id="listaAdt"></div></div>`;

    if (cad) ligarFormAdiantamento(cad);

    const carregar = async escopo => {
      const alvo = $('#listaAdt');
      alvo.innerHTML = carregando();
      try {
        const lista = await api(`/api/adiantamentos?escopo=${escopo}`);
        alvo.innerHTML = lista.length ? tabelaAdiantamentos(lista, escopo) : vazio('Nenhum adiantamento neste filtro.');
        ligarAcoesAdiantamento(alvo, () => carregar(escopo));
      } catch (e) { alvo.innerHTML = erroHtml(e); }
    };
    const inicial = opcoes[0][0];
    abas($('#abasAdt'), opcoes, inicial, carregar);
    await carregar(inicial);
  }

  function formAdiantamentoHtml(cad) {
    return `
      <details class="cartao">
        <summary><strong>Pedir adiantamento</strong> <span class="pequeno-txt">(ou cadastrar viagem)</span></summary>
        <div id="adtErro" style="margin-top:1rem"></div>
        <form id="fAdt" novalidate style="margin-top:1rem">
          <div class="campos">
            <div class="campo"><label for="aViagem">Viagem</label>
              <select id="aViagem" name="viagemId"><option value="">— sem viagem —</option>
                ${cad.viagens.map(v => `<option value="${v.id}">${esc(v.titulo)} (${data(v.dataInicio)}–${data(v.dataFim)})</option>`).join('')}</select></div>
            <div class="campo"><label for="aMoeda">Moeda</label>
              <select id="aMoeda" name="moeda">${cad.moedas.map(m => `<option value="${m.codigo}" ${m.codigo === 'USD' ? 'selected' : ''}>${m.codigo} — ${esc(m.nome)}</option>`).join('')}</select></div>
            <div class="campo"><label for="aValor">Valor</label><input id="aValor" name="valor" type="number" min="0.01" step="0.01" required></div>
            <div class="campo largo"><label for="aJust">Justificativa</label><textarea id="aJust" name="justificativa" required minlength="5" maxlength="300"></textarea></div>
          </div>
          <div class="acoes" style="margin-top:1rem"><button class="btn" type="submit">Solicitar</button></div>
        </form>
        <hr style="border:0;border-top:1px solid var(--linha);margin:1.25rem 0">
        <h3>Nova viagem</h3>
        <div id="viaErro"></div>
        <form id="fVia" novalidate>
          <div class="campos">
            <div class="campo"><label for="vTit">Título</label><input id="vTit" name="titulo" required minlength="3"></div>
            <div class="campo"><label for="vDest">Destino</label><input id="vDest" name="destino" required></div>
            <div class="campo"><label for="vPais">País (2 letras)</label><input id="vPais" name="pais" required maxlength="2" minlength="2" placeholder="US"></div>
            <div class="campo"><label for="vIni">Início</label><input id="vIni" name="dataInicio" type="date" required></div>
            <div class="campo"><label for="vFim">Fim</label><input id="vFim" name="dataFim" type="date" required></div>
          </div>
          <div class="acoes" style="margin-top:1rem"><button class="btn sec" type="submit">Cadastrar viagem</button></div>
        </form>
      </details>`;
  }

  function ligarFormAdiantamento() {
    $('#fAdt').onsubmit = async ev => {
      ev.preventDefault();
      const f = ev.target;
      if (!f.reportValidity()) return;
      const v = valoresForm(f);
      const [ok] = await executar($('button[type=submit]', f), () => api('/api/adiantamentos', {
        method: 'POST',
        body: { viagemId: v.viagemId ? Number(v.viagemId) : null, moeda: v.moeda, valor: Number(v.valor), justificativa: v.justificativa }
      }), { sucesso: 'Adiantamento solicitado.', alvoErro: $('#adtErro') });
      if (ok) navegar();
    };
    $('#fVia').onsubmit = async ev => {
      ev.preventDefault();
      const f = ev.target;
      if (!f.reportValidity()) return;
      const v = valoresForm(f);
      const [ok] = await executar($('button[type=submit]', f), () => api('/api/viagens', {
        method: 'POST', body: { ...v, pais: v.pais.toUpperCase(), finalidade: null }
      }), { sucesso: 'Viagem cadastrada.', alvoErro: $('#viaErro') });
      if (ok) navegar();
    };
  }

  function tabelaAdiantamentos(lista, escopo) {
    return `<div class="tabela-wrap"><table class="responsiva"><thead><tr>
      <th>Código</th><th>Solicitante</th><th>Viagem</th><th class="num">Valor</th><th>Status</th>
      <th class="num">Taxa / data</th><th class="num">Valor BRL</th><th>Prestar até</th><th>Ações</th></tr></thead><tbody>
      ${lista.map(a => `<tr>
        <td data-label="Código" class="mono">${esc(a.codigo)}</td>
        <td data-label="Solicitante">${esc(a.solicitante)}</td>
        <td data-label="Viagem">${esc(a.viagem || '—')}</td>
        <td data-label="Valor" class="num">${num(a.valorSolicitado)} ${esc(a.moeda)}</td>
        <td data-label="Status">${badge(a.status)} ${a.vencido ? badge('Vencido') : ''}</td>
        <td data-label="Taxa / data" class="num">${a.taxaAplicada != null ? `${num(a.taxaAplicada, 4)}<br><span class="pequeno-txt">${data(a.dataTaxa)}</span>` : '—'}</td>
        <td data-label="Valor BRL" class="num">${brl(a.valorBrl)}</td>
        <td data-label="Prestar até">${data(a.dataLimitePrestacao)}</td>
        <td data-label="Ações"><div class="acoes">${acoesAdiantamento(a, escopo)}</div>
          ${a.regraCambio ? `<div class="pequeno-txt" style="margin-top:.3rem">${esc(a.regraCambio)}</div>` : ''}</td>
      </tr>`).join('')}</tbody></table></div>`;
  }

  function acoesAdiantamento(a, escopo) {
    const b = [];
    const meu = a.solicitanteId === eu();
    if (escopo === 'pendentes' && tem('Aprovador') && a.status === 'Solicitado') {
      b.push(`<button class="btn ok pequeno" data-acao="aprovar" data-id="${a.id}">Aprovar</button>`);
      b.push(`<button class="btn perigo pequeno" data-acao="rejeitar" data-id="${a.id}">Rejeitar</button>`);
    }
    if (tem('Financeiro') && a.status === 'Aprovado' && !meu) {
      b.push(`<input type="date" aria-label="Data do pagamento" value="${hojeIso()}" max="${hojeIso()}" data-data="${a.id}" style="max-width:160px;min-height:32px">`);
      b.push(`<button class="btn ambar pequeno" data-acao="pagar" data-id="${a.id}">Pagar (PTAX)</button>`);
    }
    if (meu && a.status === 'Pago' && !a.prestacaoId)
      b.push(`<button class="btn pequeno" data-acao="prestar" data-id="${a.id}" data-codigo="${esc(a.codigo)}">Prestar contas</button>`);
    if (a.prestacaoId) b.push(`<a class="btn sec pequeno" href="#/prestacoes/${a.prestacaoId}">Ver prestação</a>`);
    return b.join('') || '<span class="pequeno-txt">—</span>';
  }

  function ligarAcoesAdiantamento(alvo, recarregar) {
    $$('[data-acao]', alvo).forEach(btn => btn.onclick = async () => {
      const id = btn.dataset.id;
      let chamada, msg;
      switch (btn.dataset.acao) {
        case 'aprovar':
          chamada = () => api(`/api/adiantamentos/${id}/aprovar`, { method: 'POST', body: { comentario: null } });
          msg = 'Adiantamento aprovado.'; break;
        case 'rejeitar': {
          const motivo = window.prompt('Motivo da rejeição:');
          if (motivo === null) return;
          chamada = () => api(`/api/adiantamentos/${id}/rejeitar`, { method: 'POST', body: { comentario: motivo } });
          msg = 'Adiantamento rejeitado.'; break;
        }
        case 'pagar': {
          const d = $(`[data-data="${id}"]`, alvo).value || null;
          chamada = () => api(`/api/adiantamentos/${id}/pagar`, { method: 'POST', body: { dataPagamento: d } });
          msg = 'Pagamento registrado com a PTAX da data.'; break;
        }
        case 'prestar': {
          const [ok, p] = await executar(btn, () => api('/api/prestacoes', {
            method: 'POST', body: { titulo: `Prestação do ${btn.dataset.codigo}`, adiantamentoId: Number(id), viagemId: null }
          }), { sucesso: 'Prestação criada.' });
          if (ok) location.hash = `#/prestacoes/${p.id}`;
          return;
        }
        default: return;
      }
      const [ok] = await executar(btn, chamada, { sucesso: msg });
      if (ok) recarregar();
    });
  }

  // =====================================================================
  // PRESTAÇÕES — lista
  // =====================================================================
  async function vPrestacoes() {
    const opcoes = [];
    if (tem('Solicitante')) opcoes.push(['minhas', 'Minhas']);
    if (tem('Aprovador') || tem('Financeiro')) opcoes.push(['pendentes', 'Pendentes para mim'], ['todas', 'Todas']);

    let formHtml = '';
    if (tem('Solicitante')) {
      const [cad, adts] = await Promise.all([api('/api/cadastros'), api('/api/adiantamentos?escopo=meus')]);
      const pagos = adts.filter(a => a.status === 'Pago' && !a.prestacaoId);
      formHtml = `
        <details class="cartao" ${pagos.length ? 'open' : ''}>
          <summary><strong>Nova prestação de contas</strong></summary>
          <div id="pcErro" style="margin-top:1rem"></div>
          <form id="fPc" novalidate style="margin-top:1rem">
            <div class="campos">
              <div class="campo"><label for="pTit">Título</label><input id="pTit" name="titulo" required minlength="3" maxlength="120"></div>
              <div class="campo"><label for="pAdt">Adiantamento pago <span class="dica">(opcional)</span></label>
                <select id="pAdt" name="adiantamentoId"><option value="">— sem adiantamento (reembolso) —</option>
                  ${pagos.map(a => `<option value="${a.id}">${esc(a.codigo)} · ${num(a.valorSolicitado)} ${esc(a.moeda)} · ${brl(a.valorBrl)}</option>`).join('')}</select></div>
              <div class="campo"><label for="pVia">Viagem <span class="dica">(opcional)</span></label>
                <select id="pVia" name="viagemId"><option value="">—</option>
                  ${cad.viagens.map(v => `<option value="${v.id}">${esc(v.titulo)}</option>`).join('')}</select></div>
            </div>
            <div class="acoes" style="margin-top:1rem"><button class="btn" type="submit">Criar prestação</button></div>
          </form>
        </details>`;
    }

    main.innerHTML = `
      <div class="cabecalho"><div><h1>Prestações de contas</h1>
        <p>Rascunho → Enviada → Aprovada/Rejeitada → Finalizada (gera reembolso ou devolução).</p></div></div>
      ${formHtml}
      <div class="cartao"><div id="abasPc"></div><div id="listaPc"></div></div>`;

    const fPc = $('#fPc');
    if (fPc) fPc.onsubmit = async ev => {
      ev.preventDefault();
      if (!fPc.reportValidity()) return;
      const v = valoresForm(fPc);
      const [ok, p] = await executar($('button[type=submit]', fPc), () => api('/api/prestacoes', {
        method: 'POST',
        body: { titulo: v.titulo, adiantamentoId: v.adiantamentoId ? Number(v.adiantamentoId) : null, viagemId: v.viagemId ? Number(v.viagemId) : null }
      }), { sucesso: 'Prestação criada.', alvoErro: $('#pcErro') });
      if (ok) location.hash = `#/prestacoes/${p.id}`;
    };

    const carregar = async escopo => {
      const alvo = $('#listaPc');
      alvo.innerHTML = carregando();
      try {
        const lista = await api(`/api/prestacoes?escopo=${escopo}`);
        alvo.innerHTML = lista.length ? `<div class="tabela-wrap"><table class="responsiva"><thead><tr>
          <th>Código</th><th>Título</th><th>Solicitante</th><th>Status</th><th>Adiantamento</th>
          <th class="num">Despesas</th><th class="num">Saldo</th></tr></thead><tbody>
          ${lista.map(p => `<tr class="clicavel" data-id="${p.id}" tabindex="0">
            <td data-label="Código" class="mono">${esc(p.codigo)}</td>
            <td data-label="Título">${esc(p.titulo)}</td>
            <td data-label="Solicitante">${esc(p.solicitante)}</td>
            <td data-label="Status">${badge(p.status)}</td>
            <td data-label="Adiantamento">${esc(p.adiantamento || '—')}</td>
            <td data-label="Despesas" class="num">${p.quantidadeDespesas} · ${brl(p.totalDespesasBrl)}</td>
            <td data-label="Saldo" class="num">${brl(p.saldoBrl)}</td></tr>`).join('')}
          </tbody></table></div>` : vazio('Nenhuma prestação neste filtro.');
        $$('tr.clicavel', alvo).forEach(tr => {
          const abrir = () => { location.hash = `#/prestacoes/${tr.dataset.id}`; };
          tr.onclick = abrir;
          tr.onkeydown = e => { if (e.key === 'Enter') abrir(); };
        });
      } catch (e) { alvo.innerHTML = erroHtml(e); }
    };
    const inicial = opcoes[0][0];
    abas($('#abasPc'), opcoes, inicial, carregar);
    await carregar(inicial);
  }

  // =====================================================================
  // PRESTAÇÃO — detalhe (lançamento de despesas, envio, aprovação, finalização)
  // =====================================================================
  async function vPrestacao(id) {
    const p = await api(`/api/prestacoes/${id}`);
    const meu = p.solicitanteId === eu();
    const editavel = meu && p.podeEditar && tem('Solicitante');
    const cad = editavel ? await api('/api/cadastros') : null;

    const saldoClasse = p.saldoBrl > 0 ? 'saldo-pos' : p.saldoBrl < 0 ? 'saldo-neg' : '';
    const saldoTexto = p.saldoBrl > 0 ? 'Colaborador devolve' : p.saldoBrl < 0 ? 'Empresa reembolsa' : 'Quitado';

    const botoes = [];
    if (editavel) botoes.push(`<button class="btn" id="bEnviar" ${p.despesas.length ? '' : 'disabled'}>Enviar para aprovação</button>`);
    if (!meu && tem('Aprovador') && p.status === 'Enviada') {
      botoes.push('<button class="btn ok" id="bAprovar">Aprovar</button>');
      botoes.push('<button class="btn perigo" id="bRejeitar">Rejeitar</button>');
    }
    if (!meu && tem('Financeiro') && p.status === 'Aprovada') botoes.push('<button class="btn ambar" id="bFinalizar">Finalizar e gerar acerto</button>');
    botoes.push(`<a class="btn sec" href="#/prestacoes/${p.id}/relatorio">Relatório de reconciliação</a>`);

    main.innerHTML = `
      <div class="cabecalho">
        <div><p class="mono">${esc(p.codigo)}</p><h1>${esc(p.titulo)} ${badge(p.status)}</h1>
          <p>Solicitante: ${esc(p.solicitante)}${p.viagem ? ` · Viagem: ${esc(p.viagem.titulo)} (${data(p.viagem.dataInicio)} a ${data(p.viagem.dataFim)})` : ''}</p></div>
        <a class="btn sec pequeno" href="#/prestacoes">← Voltar</a>
      </div>
      <div id="pErro"></div>

      <div class="cartao">
        <div class="resumo">
          <div><span>Adiantamento</span><strong>${p.adiantamento ? `${num(p.adiantamento.valorSolicitado)} ${esc(p.adiantamento.moeda)}` : '—'}</strong>
            ${p.adiantamento ? `<span>${esc(p.adiantamento.codigo)} · taxa ${num(p.adiantamento.taxaAplicada, 4)} de ${data(p.adiantamento.dataTaxa)}</span>` : ''}</div>
          <div><span>Adiantado em BRL</span><strong>${brl(p.valorAdiantadoBrl)}</strong></div>
          <div><span>Total de despesas</span><strong>${brl(p.totalDespesasBrl)}</strong></div>
          <div class="${saldoClasse}"><span>Saldo · ${saldoTexto}</span><strong>${brl(Math.abs(p.saldoBrl))}</strong></div>
        </div>
        ${!meu && tem('Aprovador') && p.status === 'Enviada' ? `
          <div class="campo" style="margin-top:1rem"><label for="comentario">Comentário da decisão <span class="dica">(obrigatório para rejeitar)</span></label>
          <textarea id="comentario" maxlength="300"></textarea></div>` : ''}
        <div class="acoes" style="margin-top:1rem">${botoes.join('')}</div>
      </div>

      ${editavel ? formDespesaHtml(p, cad) : ''}

      <div class="cartao">
        <h2>Despesas (${p.despesas.length})</h2>
        ${p.despesas.length ? tabelaDespesas(p, editavel) : vazio('Nenhuma despesa lançada ainda.')}
      </div>

      ${p.pagamentos.length ? `<div class="cartao"><h2>Acerto financeiro</h2>${tabelaPagamentos(p.pagamentos, false)}</div>` : ''}

      <div class="grade grade-2">
        <div class="cartao"><h2>Aprovações</h2>
          ${p.aprovacoes.length ? `<ul class="linha-tempo">${p.aprovacoes.map(a => `<li><strong>${esc(a.decisao)}</strong> por ${esc(a.aprovador)}
            <div class="pequeno-txt">${dataHora(a.decididoEm)}</div>${a.comentario ? `<div>“${esc(a.comentario)}”</div>` : ''}</li>`).join('')}</ul>` : vazio('Ainda sem decisão.')}
        </div>
        <div class="cartao"><h2>Histórico</h2>
          ${p.historico.length ? `<ul class="linha-tempo">${p.historico.map(h => `<li>${h.de ? `${esc(h.de)} → ` : ''}<strong>${esc(h.para)}</strong> · ${esc(h.usuario)}
            <div class="pequeno-txt">${dataHora(h.em)}</div>${h.observacao ? `<div class="pequeno-txt">${esc(h.observacao)}</div>` : ''}</li>`).join('')}</ul>` : vazio('Sem histórico.')}
        </div>
      </div>`;

    const erroBox = $('#pErro');
    const acao = async (btnId, caminho, body, msg) => {
      const btn = $('#' + btnId);
      if (!btn) return;
      btn.onclick = async () => {
        const corpo = typeof body === 'function' ? body() : body;
        if (corpo === false) return;
        const [ok] = await executar(btn, () => api(`/api/prestacoes/${p.id}/${caminho}`, { method: 'POST', body: corpo }),
          { sucesso: msg, alvoErro: erroBox });
        if (ok) vPrestacao(p.id);
      };
    };
    acao('bEnviar', 'enviar', undefined, 'Prestação enviada para aprovação.');
    acao('bAprovar', 'aprovar', () => ({ comentario: nulo($('#comentario').value) }), 'Prestação aprovada.');
    acao('bRejeitar', 'rejeitar', () => ({ comentario: $('#comentario').value }), 'Prestação rejeitada.');
    acao('bFinalizar', 'finalizar', undefined, 'Prestação finalizada. Acerto gerado.');

    if (editavel) ligarFormDespesa(p);
    ligarAcoesDespesa(p, erroBox);
  }

  function tabelaDespesas(p, editavel) {
    return `<div class="tabela-wrap"><table class="responsiva"><thead><tr>
      <th>Data</th><th>Despesa</th><th class="num">Valor original</th><th class="num">Taxa</th><th>Data da taxa / regra</th>
      <th class="num">Valor BRL</th><th>Comprovante</th>${editavel ? '<th>Ações</th>' : ''}</tr></thead><tbody>
      ${p.despesas.map(d => `<tr>
        <td data-label="Data">${data(d.dataDespesa)}</td>
        <td data-label="Despesa"><strong>${esc(d.descricao)}</strong><div class="pequeno-txt">${esc(d.categoria)} · ${esc(d.centroCusto)}${d.tags.length ? ' · ' + d.tags.map(esc).join(', ') : ''}</div>
          ${d.foraDaPolitica ? `<span class="badge st-Fora">Acima do limite</span><div class="pequeno-txt">Justificativa: ${esc(d.justificativa)}</div>` : ''}</td>
        <td data-label="Valor original" class="num">${num(d.valorOriginal)} ${esc(d.moeda)}</td>
        <td data-label="Taxa" class="num mono">${num(d.taxaAplicada, 4)}</td>
        <td data-label="Data da taxa / regra"><strong>${data(d.dataTaxa)}</strong>${d.origemCotacao ? ` <span class="pequeno-txt">(${esc(d.origemCotacao)})</span>` : ''}<div class="pequeno-txt">${esc(d.regraCambio)}</div></td>
        <td data-label="Valor BRL" class="num"><strong>${brl(d.valorBrl)}</strong></td>
        <td data-label="Comprovante">${d.comprovante
          ? `${badge('Aprovado').replace(/>[^<]*</, `>${esc(d.comprovante.tipo)}<`)}<div class="pequeno-txt">nº ${esc(d.comprovante.numeroDocumento)} · ${esc(d.comprovante.emitente)}</div>`
          : (d.exigeComprovante ? badge('Rejeitado').replace(/>[^<]*</, '>Obrigatório<') : '<span class="pequeno-txt">Dispensado</span>')}</td>
        ${editavel ? `<td data-label="Ações"><div class="acoes">
          ${d.comprovante ? '' : `<button class="btn sec pequeno" data-comp="${d.id}" data-valor="${d.valorOriginal}" data-dt="${d.dataDespesa}">Anexar comprovante</button>`}
          <button class="btn perigo pequeno" data-rem="${d.id}">Remover</button></div>
          <div id="comp-${d.id}"></div></td>` : ''}
      </tr>`).join('')}</tbody>
      <tfoot><tr><td colspan="5">Total</td><td class="num">${brl(p.totalDespesasBrl)}</td><td colspan="${editavel ? 2 : 1}"></td></tr></tfoot>
    </table></div>`;
  }

  function camposComprovante(prefixo, valorPadrao = '', dataPadrao = '') {
    return `
      <div class="campos">
        <div class="campo"><label for="${prefixo}Tipo">Tipo</label>
          <select id="${prefixo}Tipo" name="compTipo"><option value="">— sem comprovante agora —</option>
            <option value="Recibo">Recibo / invoice</option><option value="NotaFiscal">Nota fiscal (NF-e)</option></select></div>
        <div class="campo"><label for="${prefixo}Num">Número</label><input id="${prefixo}Num" name="compNumero" maxlength="60"></div>
        <div class="campo"><label for="${prefixo}Data">Emissão</label><input id="${prefixo}Data" name="compData" type="date" value="${esc(dataPadrao)}"></div>
        <div class="campo"><label for="${prefixo}Valor">Valor no documento</label><input id="${prefixo}Valor" name="compValor" type="number" step="0.01" min="0.01" value="${esc(valorPadrao)}"></div>
        <div class="campo" data-tipo="Recibo"><label for="${prefixo}Prest">Prestador</label><input id="${prefixo}Prest" name="compPrestador" maxlength="120"></div>
        <div class="campo" data-tipo="Recibo"><label for="${prefixo}Pais">País (2 letras)</label><input id="${prefixo}Pais" name="compPais" maxlength="2" placeholder="US"></div>
        <div class="campo" data-tipo="NotaFiscal"><label for="${prefixo}Chave">Chave de acesso (44 dígitos)</label><input id="${prefixo}Chave" name="compChave" inputmode="numeric" maxlength="54"></div>
        <div class="campo" data-tipo="NotaFiscal"><label for="${prefixo}Cnpj">CNPJ do emitente</label><input id="${prefixo}Cnpj" name="compCnpj" inputmode="numeric" maxlength="18"></div>
        <div class="campo" data-tipo="NotaFiscal"><label for="${prefixo}Razao">Razão social</label><input id="${prefixo}Razao" name="compRazao" maxlength="120"></div>
      </div>`;
  }

  function alternarCamposComprovante(raiz, prefixo) {
    const sel = $(`#${prefixo}Tipo`, raiz);
    const atualizar = () => $$('[data-tipo]', raiz).forEach(el => { el.style.display = el.dataset.tipo === sel.value ? '' : 'none'; });
    sel.onchange = atualizar;
    atualizar();
  }

  function lerComprovante(v) {
    if (!v.compTipo) return null;
    return {
      tipo: v.compTipo, numeroDocumento: v.compNumero, dataEmissao: v.compData, valorDocumento: Number(v.compValor),
      nomePrestador: nulo(v.compPrestador), paisEmissao: nulo((v.compPais || '').toUpperCase()), documentoPrestador: null,
      chaveAcesso: nulo(v.compChave), cnpjEmitente: nulo(v.compCnpj), razaoSocialEmitente: nulo(v.compRazao)
    };
  }

  function formDespesaHtml(p, cad) {
    const moedaPadrao = p.adiantamento ? p.adiantamento.moeda : 'USD';
    let dataPadrao = hojeIso();
    if (p.viagem && p.viagem.dataInicio < dataPadrao) dataPadrao = p.viagem.dataInicio;
    return `
      <div class="cartao">
        <h2>Lançar despesa</h2>
        <p class="pequeno-txt">Ao salvar, a API consulta a PTAX da data da despesa no Banco Central, registra a taxa e a data usadas e converte para BRL.</p>
        <div id="dErro"></div>
        <form id="fDesp" novalidate>
          <div class="campos">
            <div class="campo"><label for="dCat">Categoria</label><select id="dCat" name="categoriaId" required>
              ${cad.categorias.map(c => `<option value="${c.id}">${esc(c.nome)}</option>`).join('')}</select></div>
            <div class="campo"><label for="dCc">Centro de custo</label><select id="dCc" name="centroCustoId" required>
              ${cad.centrosCusto.map(c => `<option value="${c.id}">${esc(c.codigo)} — ${esc(c.nome)}</option>`).join('')}</select></div>
            <div class="campo"><label for="dMoeda">Moeda</label><select id="dMoeda" name="moeda">
              ${cad.moedas.map(m => `<option value="${m.codigo}" ${m.codigo === moedaPadrao ? 'selected' : ''}>${m.codigo}</option>`).join('')}</select></div>
            <div class="campo"><label for="dData">Data da despesa</label><input id="dData" name="dataDespesa" type="date" value="${dataPadrao}" max="${hojeIso()}" required></div>
            <div class="campo"><label for="dValor">Valor (na moeda)</label><input id="dValor" name="valorOriginal" type="number" min="0.01" step="0.01" required></div>
            <div class="campo largo"><label for="dDesc">Descrição</label><input id="dDesc" name="descricao" required minlength="3" maxlength="150"></div>
            <div class="campo largo"><label for="dJust">Justificativa <span class="dica">(obrigatória se exceder o limite da categoria)</span></label><input id="dJust" name="justificativa" maxlength="300"></div>
            ${cad.tags.length ? `<div class="campo largo"><span style="font-weight:600;font-size:.9rem">Tags</span><div class="acoes">
              ${cad.tags.map(t => `<label style="font-weight:400"><input type="checkbox" name="tag" value="${t.id}" style="width:auto;min-height:auto"> ${esc(t.nome)}</label>`).join('')}</div></div>` : ''}
          </div>
          <div id="previa" style="margin:1rem 0"></div>
          <fieldset><legend>Comprovante</legend>${camposComprovante('n')}</fieldset>
          <div class="acoes" style="margin-top:1rem"><button class="btn" type="submit">Salvar despesa</button></div>
        </form>
      </div>`;
  }

  function ligarFormDespesa(p) {
    const f = $('#fDesp');
    alternarCamposComprovante(f, 'n');

    // Prévia da conversão: consulta a rota pública de cotação enquanto o usuário preenche.
    let timer;
    const previa = () => {
      clearTimeout(timer);
      timer = setTimeout(async () => {
        const alvo = $('#previa');
        const moeda = f.moeda.value, dt = f.dataDespesa.value, valor = f.valorOriginal.value;
        if (!dt) { alvo.innerHTML = ''; return; }
        if (moeda === 'BRL') { alvo.innerHTML = '<div class="alerta info">Despesa em BRL: taxa 1, sem consulta à PTAX.</div>'; return; }
        alvo.innerHTML = carregando('Consultando PTAX…');
        try {
          const qs = new URLSearchParams({ data: dt });
          if (valor && Number(valor) > 0) qs.set('valor', valor);
          const c = await api(`/api/publico/cotacoes/${moeda}?${qs}`);
          alvo.innerHTML = `<div class="pequeno-txt" style="margin-bottom:.3rem">Prévia da conversão (a taxa é gravada ao salvar):</div>${cotacaoHtml(c)}`;
        } catch (e) { alvo.innerHTML = erroHtml(e); }
      }, 450);
    };
    ['moeda', 'dataDespesa', 'valorOriginal'].forEach(n => f[n].addEventListener('change', previa));
    f.valorOriginal.addEventListener('input', () => { if (!f.compValor.value || f.compValor.dataset.auto) { f.compValor.value = f.valorOriginal.value; f.compValor.dataset.auto = '1'; } });
    f.dataDespesa.addEventListener('change', () => { if (!f.compData.value) f.compData.value = f.dataDespesa.value; });
    previa();

    f.onsubmit = async ev => {
      ev.preventDefault();
      if (!f.reportValidity()) return;
      const v = valoresForm(f);
      const body = {
        categoriaId: Number(v.categoriaId), centroCustoId: Number(v.centroCustoId), moeda: v.moeda,
        dataDespesa: v.dataDespesa, valorOriginal: Number(v.valorOriginal), descricao: v.descricao,
        justificativa: nulo(v.justificativa),
        tagIds: $$('input[name=tag]:checked', f).map(x => Number(x.value)),
        comprovante: lerComprovante(v)
      };
      const [ok] = await executar($('button[type=submit]', f),
        () => api(`/api/prestacoes/${p.id}/despesas`, { method: 'POST', body }),
        { sucesso: 'Despesa lançada e convertida.', alvoErro: $('#dErro') });
      if (ok) vPrestacao(p.id);
    };
  }

  function ligarAcoesDespesa(p, erroBox) {
    $$('[data-rem]').forEach(btn => btn.onclick = async () => {
      if (!window.confirm('Remover esta despesa?')) return;
      const [ok] = await executar(btn, () => api(`/api/prestacoes/${p.id}/despesas/${btn.dataset.rem}`, { method: 'DELETE' }),
        { sucesso: 'Despesa removida.', alvoErro: erroBox });
      if (ok) vPrestacao(p.id);
    });
    $$('[data-comp]').forEach(btn => btn.onclick = () => {
      const did = btn.dataset.comp;
      const box = $(`#comp-${did}`);
      if (box.innerHTML) { box.innerHTML = ''; return; }
      box.innerHTML = `<form class="cartao" style="margin-top:.5rem" novalidate>${camposComprovante('c' + did, btn.dataset.valor, btn.dataset.dt)}
        <div class="acoes" style="margin-top:.75rem"><button class="btn pequeno" type="submit">Salvar comprovante</button></div><div class="erro-comp"></div></form>`;
      const form = $('form', box);
      $(`#c${did}Tipo`, form).value = 'Recibo';
      alternarCamposComprovante(form, 'c' + did);
      form.onsubmit = async ev => {
        ev.preventDefault();
        const comp = lerComprovante(valoresForm(form));
        if (!comp) { toast('Escolha o tipo de comprovante.', 'erro'); return; }
        const [ok] = await executar($('button[type=submit]', form),
          () => api(`/api/prestacoes/${p.id}/despesas/${did}/comprovante`, { method: 'PUT', body: comp }),
          { sucesso: 'Comprovante registrado.', alvoErro: $('.erro-comp', form) });
        if (ok) vPrestacao(p.id);
      };
    });
  }

  // =====================================================================
  // RELATÓRIO DE RECONCILIAÇÃO
  // =====================================================================
  async function vRelatorio(id) {
    const r = await api(`/api/prestacoes/${id}/reconciliacao`);
    const classe = r.saldoBrl > 0 ? 'aviso' : r.saldoBrl < 0 ? 'ok' : 'info';
    main.innerHTML = `
      <div class="cabecalho">
        <div><p class="mono">${esc(r.prestacao)} · gerado em ${dataHora(r.geradoEmUtc)}</p>
          <h1>Reconciliação: ${esc(r.titulo)}</h1><p>${esc(r.solicitante)} · ${badge(r.status)}</p></div>
        <div class="acoes"><a class="btn sec" href="#/prestacoes/${id}">← Prestação</a><button class="btn" onclick="window.print()">Imprimir / PDF</button></div>
      </div>

      <div class="cartao">
        <h2>1. Adiantamento</h2>
        ${r.adiantamento ? `<div class="resumo">
          <div><span>Código</span><strong>${esc(r.adiantamento)}</strong></div>
          <div><span>Valor na moeda</span><strong>${num(r.valorAdiantadoMoeda)} ${esc(r.moedaAdiantamento)}</strong></div>
          <div><span>Taxa · data da taxa</span><strong>${num(r.taxaAdiantamento, 4)}</strong><span>${data(r.dataTaxaAdiantamento)}</span></div>
          <div><span>Valor em BRL</span><strong>${brl(r.valorAdiantadoBrl)}</strong></div>
        </div><p class="pequeno-txt" style="margin-top:.5rem">${esc(r.regraCambioAdiantamento || '')}</p>` : '<p>Sem adiantamento: o total das despesas é reembolsado.</p>'}
      </div>

      <div class="cartao">
        <h2>2. Despesas</h2>
        ${r.despesas.length ? `<div class="tabela-wrap"><table class="responsiva"><thead><tr>
          <th>Data</th><th>Descrição</th><th class="num">Valor</th><th class="num">Taxa</th><th>Data da taxa</th><th class="num">BRL</th><th class="num">Variação cambial</th></tr></thead><tbody>
          ${r.despesas.map(l => `<tr>
            <td data-label="Data">${data(l.data)}</td>
            <td data-label="Descrição">${esc(l.descricao)}<div class="pequeno-txt">${esc(l.categoria)} · ${esc(l.regraCambio)}</div></td>
            <td data-label="Valor" class="num">${num(l.valorOriginal)} ${esc(l.moeda)}</td>
            <td data-label="Taxa" class="num mono">${num(l.taxa, 4)}</td>
            <td data-label="Data da taxa">${data(l.dataTaxa)}</td>
            <td data-label="BRL" class="num">${brl(l.valorBrl)}</td>
            <td data-label="Variação cambial" class="num">${l.variacaoCambialBrl == null ? '—' : brl(l.variacaoCambialBrl)}</td></tr>`).join('')}
          </tbody><tfoot><tr><td colspan="5">Total</td><td class="num">${brl(r.totalDespesasBrl)}</td><td class="num">${brl(r.variacaoCambialBrl)}</td></tr></tfoot></table></div>`
          : vazio('Sem despesas.')}
      </div>

      <div class="cartao">
        <h2>3. Resultado</h2>
        <div class="resumo">
          <div><span>Adiantado (BRL)</span><strong>${brl(r.valorAdiantadoBrl)}</strong></div>
          <div><span>(−) Despesas (BRL)</span><strong>${brl(r.totalDespesasBrl)}</strong></div>
          <div><span>(=) Saldo (BRL)</span><strong>${brl(r.saldoBrl)}</strong></div>
          ${r.adiantamento ? `<div><span>Saldo na moeda</span><strong>${num(r.saldoNaMoedaDoAdiantamento)} ${esc(r.moedaAdiantamento)}</strong></div>` : ''}
        </div>
        <div class="alerta ${classe}" style="margin-top:1rem"><strong>${esc(r.resultado)}</strong><div>${esc(r.explicacao)}</div></div>
        <p>${r.conferido ? '✅ <strong>Reconciliação conferida</strong>: o saldo em BRL fecha com o saldo na moeda, a variação cambial e as despesas em outras moedas.'
          : '⚠️ <strong>Diferença na conferência</strong> — verifique arredondamentos.'}</p>
        ${r.pagamentoAcerto ? `<h3>Acerto gerado</h3>${tabelaPagamentos([r.pagamentoAcerto], false)}`
          : (r.status === 'Finalizada' ? '<p class="pequeno-txt">Saldo zero: nenhum acerto necessário.</p>' : '<p class="pequeno-txt">O acerto (reembolso/devolução) é gerado quando o financeiro finaliza a prestação.</p>')}
      </div>`;
  }

  // =====================================================================
  // PAGAMENTOS (financeiro)
  // =====================================================================
  function tabelaPagamentos(lista, comAcao) {
    return `<div class="tabela-wrap"><table class="responsiva"><thead><tr>
      <th>Tipo</th><th>Origem</th><th>Colaborador</th><th class="num">Valor</th><th>Vencimento</th><th>Status</th>${comAcao ? '<th>Ações</th>' : ''}</tr></thead><tbody>
      ${lista.map(p => `<tr>
        <td data-label="Tipo">${esc(rotuloTipo[p.tipo] || p.tipo)}<div class="pequeno-txt">${esc(p.descricao)}</div></td>
        <td data-label="Origem" class="mono">${esc(p.origem || '—')}</td>
        <td data-label="Colaborador">${esc(p.colaborador)}</td>
        <td data-label="Valor" class="num">${brl(p.valorBrl)}</td>
        <td data-label="Vencimento">${data(p.dataVencimento)} ${p.vencido ? badge('Vencido') : ''}</td>
        <td data-label="Status">${badge(p.status)}${p.dataLiquidacao ? `<div class="pequeno-txt">em ${data(p.dataLiquidacao)}</div>` : ''}</td>
        ${comAcao ? `<td data-label="Ações">${p.status === 'Pendente'
          ? `<div class="acoes"><input type="date" value="${hojeIso()}" max="${hojeIso()}" data-liq-data="${p.id}" aria-label="Data da liquidação" style="max-width:160px;min-height:32px">
             <button class="btn ok pequeno" data-liq="${p.id}">Liquidar</button></div>` : '—'}</td>` : ''}
      </tr>`).join('')}</tbody></table></div>`;
  }

  async function vPagamentos() {
    main.innerHTML = `
      <div class="cabecalho"><div><h1>Pagamentos e vencimentos</h1>
        <p>Reembolsos e devoluções gerados na finalização, com vencimento em dias úteis (pula fins de semana e feriados).</p></div></div>
      <div class="cartao"><div id="abasPag"></div><div id="listaPag"></div></div>`;
    const carregar = async status => {
      const alvo = $('#listaPag');
      alvo.innerHTML = carregando();
      try {
        const lista = await api(`/api/pagamentos?status=${status}`);
        alvo.innerHTML = lista.length ? tabelaPagamentos(lista, true) : vazio('Nenhum pagamento neste filtro.');
        $$('[data-liq]', alvo).forEach(btn => btn.onclick = async () => {
          const d = $(`[data-liq-data="${btn.dataset.liq}"]`, alvo).value || null;
          const [ok] = await executar(btn, () => api(`/api/pagamentos/${btn.dataset.liq}/liquidar`, { method: 'POST', body: { dataLiquidacao: d } }),
            { sucesso: 'Pagamento liquidado.' });
          if (ok) carregar(status);
        });
      } catch (e) { alvo.innerHTML = erroHtml(e); }
    };
    abas($('#abasPag'), [['pendentes', 'Pendentes'], ['vencidos', 'Vencidos'], ['liquidados', 'Liquidados'], ['todos', 'Todos']], 'pendentes', carregar);
    await carregar('pendentes');
  }

  // =====================================================================
  // CATEGORIAS (CRUD — edição pelo financeiro)
  // =====================================================================
  async function vCategorias() {
    const lista = await api('/api/categorias');
    const pode = tem('Financeiro');
    main.innerHTML = `
      <div class="cabecalho"><div><h1>Categorias e políticas</h1>
        <p>Limites em BRL por item. Alterar limites cria nova política vigente a partir de hoje (histórico preservado).</p></div></div>
      ${pode ? `<div class="cartao"><h2 id="tituloCat">Nova categoria</h2><div id="catErro"></div>
        <form id="fCat" novalidate><input type="hidden" name="id">
          <div class="campos">
            <div class="campo"><label for="kNome">Nome</label><input id="kNome" name="nome" required minlength="3" maxlength="60"></div>
            <div class="campo"><label for="kLim">Limite por item (R$)</label><input id="kLim" name="limitePorItemBrl" type="number" min="0.01" step="0.01" required></div>
            <div class="campo"><label for="kComp">Comprovante acima de (R$)</label><input id="kComp" name="comprovanteObrigatorioAcimaBrl" type="number" min="0" step="0.01" required value="0"></div>
            <div class="campo"><label for="kAtiva">Situação</label><select id="kAtiva" name="ativa"><option value="true">Ativa</option><option value="false">Inativa</option></select></div>
            <div class="campo largo"><label for="kDesc">Descrição</label><input id="kDesc" name="descricao" maxlength="200"></div>
          </div>
          <div class="acoes" style="margin-top:1rem"><button class="btn" type="submit">Salvar</button><button class="btn sec" type="reset" id="kLimpar">Limpar</button></div>
        </form></div>` : ''}
      <div class="cartao">${lista.length ? `<div class="tabela-wrap"><table class="responsiva"><thead><tr>
        <th>Categoria</th><th class="num">Limite/item</th><th class="num">Comprovante acima de</th><th>Vigente desde</th><th>Situação</th><th class="num">Despesas</th>${pode ? '<th>Ações</th>' : ''}</tr></thead><tbody>
        ${lista.map(c => `<tr>
          <td data-label="Categoria"><strong>${esc(c.nome)}</strong><div class="pequeno-txt">${esc(c.descricao || '')}</div></td>
          <td data-label="Limite/item" class="num">${brl(c.limitePorItemBrl)}</td>
          <td data-label="Comprovante acima de" class="num">${brl(c.comprovanteObrigatorioAcimaBrl)}</td>
          <td data-label="Vigente desde">${data(c.politicaVigenteDesde)}</td>
          <td data-label="Situação">${c.ativa ? badge('Aprovado').replace(/>[^<]*</, '>Ativa<') : badge('Rejeitado').replace(/>[^<]*</, '>Inativa<')}</td>
          <td data-label="Despesas" class="num">${c.quantidadeDespesas}</td>
          ${pode ? `<td data-label="Ações"><div class="acoes"><button class="btn sec pequeno" data-edit="${c.id}">Editar</button>
            <button class="btn perigo pequeno" data-del="${c.id}">Excluir</button></div></td>` : ''}
        </tr>`).join('')}</tbody></table></div>` : vazio('Nenhuma categoria.')}</div>`;

    if (!pode) return;
    const f = $('#fCat');
    $$('[data-edit]').forEach(b => b.onclick = () => {
      const c = lista.find(x => x.id === Number(b.dataset.edit));
      f.id.value = c.id; f.nome.value = c.nome; f.descricao.value = c.descricao || '';
      f.limitePorItemBrl.value = c.limitePorItemBrl ?? ''; f.comprovanteObrigatorioAcimaBrl.value = c.comprovanteObrigatorioAcimaBrl ?? 0;
      f.ativa.value = String(c.ativa);
      $('#tituloCat').textContent = `Editar: ${c.nome}`;
      f.scrollIntoView({ behavior: 'smooth' }); f.nome.focus();
    });
    $('#kLimpar').onclick = () => { f.id.value = ''; $('#tituloCat').textContent = 'Nova categoria'; };
    $$('[data-del]').forEach(b => b.onclick = async () => {
      if (!window.confirm('Excluir esta categoria?')) return;
      const [ok] = await executar(b, () => api(`/api/categorias/${b.dataset.del}`, { method: 'DELETE' }),
        { sucesso: 'Categoria excluída.', alvoErro: $('#catErro') });
      if (ok) vCategorias();
    });
    f.onsubmit = async ev => {
      ev.preventDefault();
      if (!f.reportValidity()) return;
      const v = valoresForm(f);
      const body = { nome: v.nome, descricao: nulo(v.descricao), ativa: v.ativa === 'true',
        limitePorItemBrl: Number(v.limitePorItemBrl), comprovanteObrigatorioAcimaBrl: Number(v.comprovanteObrigatorioAcimaBrl) };
      const [ok] = await executar($('button[type=submit]', f),
        () => v.id ? api(`/api/categorias/${v.id}`, { method: 'PUT', body }) : api('/api/categorias', { method: 'POST', body }),
        { sucesso: v.id ? 'Categoria atualizada.' : 'Categoria criada.', alvoErro: $('#catErro') });
      if (ok) vCategorias();
    };
  }

  // ---------------- Início ----------------
  navegar();
})();
