document.getElementById('imprimir')?.addEventListener('click', () => window.print());

// Pede confirmação antes das ações que não têm volta.
document.addEventListener('submit', evento => {
    const pergunta = evento.target.dataset.confirmar;
    if (pergunta && !confirm(pergunta)) evento.preventDefault();
});

// "Enviar e aguardar o cliente" usa o mesmo texto do comentário, com o nome de campo que a outra ação espera.
document.querySelectorAll('button[data-nome]').forEach(botao =>
    botao.addEventListener('click', () => botao.form.querySelector('textarea').name = botao.dataset.nome));

// Avisa na hora que o arquivo é grande demais. O servidor confere de novo.
document.querySelectorAll('input[type=file][data-limite]').forEach(campo =>
    campo.addEventListener('change', () => {
        const grande = campo.files[0]?.size > Number(campo.dataset.limite);
        campo.setCustomValidity(grande ? 'O arquivo passa de 5 MB.' : '');
        campo.reportValidity();
    }));

// Mostra os números do dia ao passar o mouse ou navegar com Tab no gráfico.
document.querySelectorAll('.grafico').forEach(grafico => {
    const dica = grafico.querySelector('.dica');
    grafico.querySelectorAll('.dia').forEach(dia => {
        const mostrar = () => {
            const area = grafico.getBoundingClientRect(), alvo = dia.getBoundingClientRect();
            dica.textContent = dia.dataset.dica;
            dica.hidden = false;
            const x = alvo.left - area.left + alvo.width / 2 - dica.offsetWidth / 2;
            dica.style.left = Math.max(0, Math.min(x, area.width - dica.offsetWidth)) + 'px';
        };
        const esconder = () => dica.hidden = true;
        dia.addEventListener('pointerenter', mostrar);
        dia.addEventListener('focus', mostrar);
        dia.addEventListener('pointerleave', esconder);
        dia.addEventListener('blur', esconder);
    });
});

// O primeiro acesso pode demorar, porque o banco gratuito dorme. O botão mostra que o clique funcionou,
// e um segundo clique não envia de novo.
document.addEventListener('submit', evento => {
    const formulario = evento.target;
    if (evento.defaultPrevented || formulario.method === 'get') return;
    if (formulario.classList.contains('enviando')) return evento.preventDefault();
    formulario.classList.add('enviando');
});
window.addEventListener('pageshow', () =>
    document.querySelectorAll('.enviando').forEach(f => f.classList.remove('enviando')));

// Sino: busca avisos novos a cada 30 segundos. Para quando a aba está escondida ou parada há 10 minutos,
// para não gastar o servidor à toa.
const titulo = document.title;
let ultimaAcao = Date.now();
['pointermove', 'keydown', 'scroll'].forEach(nome =>
    addEventListener(nome, () => ultimaAcao = Date.now(), { passive: true }));

function mostrarTotal(sino) {
    const total = Number(sino.dataset.naoLidos);
    document.title = total ? `(${total}) ${titulo}` : titulo;
}

async function atualizarSino() {
    const atual = document.querySelector('.sino');
    if (!atual || atual.open || document.hidden || Date.now() - ultimaAcao > 10 * 60_000) return;

    const resposta = await fetch('/Avisos/Sino').catch(() => null);
    if (!resposta?.ok || resposta.redirected) return; // sem rede, ou a sessão terminou

    const novo = new DOMParser().parseFromString(await resposta.text(), 'text/html').querySelector('.sino');
    if (!novo) return;
    const chegou = Number(novo.dataset.ultimo) > Number(atual.dataset.ultimo);
    atual.replaceWith(novo);
    mostrarTotal(novo);

    if (chegou && novo.querySelector('.nao-lido')) {
        document.querySelector('.novidade')?.remove();
        const caixa = document.createElement('div');
        caixa.className = 'novidade avisos nao-lido';
        caixa.setAttribute('role', 'status');
        caixa.append(novo.querySelector('.nao-lido a').cloneNode(true));
        document.body.append(caixa);
        setTimeout(() => caixa.remove(), 12_000);
    }
}

if (document.querySelector('.sino')) {
    mostrarTotal(document.querySelector('.sino'));
    setInterval(atualizarSino, 30_000);
    document.addEventListener('visibilitychange', () => { ultimaAcao = Date.now(); atualizarSino(); });
    document.addEventListener('click', evento => {
        const sino = document.querySelector('.sino[open]');
        if (sino && !sino.contains(evento.target)) sino.open = false;
    });
}
