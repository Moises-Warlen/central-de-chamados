using CentralChamados.Web.Dominio;
using CentralChamados.Web.Infra;
using CentralChamados.Web.Models;
using CentralChamados.Web.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CentralChamados.Web.Controllers;

// Não precisa de [Authorize] aqui: o Program.cs exige login em todas as páginas.
public class ChamadosController(ChamadoService chamados, ClienteService clientes, AvisoService avisos) : Controller
{
    // Maior que o limite do arquivo, para quem passa um pouco receber a mensagem certa em vez de um erro.
    private const int LimiteDoEnvio = 4 * Anexo.TamanhoMaximo;

    private UsuarioAtual Atual => User.ParaUsuarioAtual();

    public async Task<IActionResult> Index([FromQuery] FiltroChamados filtro)
    {
        ViewData["Filtro"] = filtro;
        await PrepararListasAsync();
        return View(await chamados.ListarAsync(Atual, filtro));
    }

    public async Task<IActionResult> Detalhes(int id)
    {
        var chamado = await chamados.ObterAsync(id, Atual);
        if (chamado is null)
            return NotFound();

        await avisos.MarcarComoLidosAsync(Atual, id);
        await PrepararListasAsync();
        return View(chamado);
    }

    public async Task<IActionResult> Novo(int? clienteId)
    {
        await PrepararListasAsync();
        return View(new NovoChamadoForm { ClienteId = clienteId });
    }

    [HttpPost, RequestSizeLimit(LimiteDoEnvio)]
    public async Task<IActionResult> Novo(NovoChamadoForm form, IFormFile? arquivo)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var id = await chamados.AbrirAsync(Atual, form.Titulo, form.Descricao, form.Prioridade, form.ClienteId, form.Tipo);
                TempData["Sucesso"] = "Chamado aberto. Você pode acompanhar tudo por aqui.";
                return arquivo is null
                    ? RedirectToAction(nameof(Detalhes), new { id })
                    : await Anexar(id, arquivo); // se o arquivo for recusado, o chamado continua aberto
            }
            catch (RegraDeNegocioException erro)
            {
                ModelState.AddModelError("", erro.Message);
            }
        }

        await PrepararListasAsync();
        return View(form);
    }

    public async Task<IActionResult> Editar(int id)
    {
        var chamado = await chamados.ObterAsync(id, Atual);
        return chamado is null
            ? NotFound()
            : View(new EditarChamadoForm
            {
                Titulo = chamado.Titulo, Descricao = chamado.Descricao, Prioridade = chamado.Prioridade,
                Tipo = chamado.Tipo
            });
    }

    [HttpPost]
    public async Task<IActionResult> Editar(int id, EditarChamadoForm form) =>
        ModelState.IsValid
            ? await ExecutarAsync(id,
                () => chamados.EditarAsync(id, Atual, form.Titulo, form.Descricao, form.Prioridade, form.Tipo), "Chamado alterado.")
            : View(form);

    [HttpPost, Authorize(Roles = Perfis.Tecnico)]
    public Task<IActionResult> Assumir(int id) =>
        ExecutarAsync(id, () => chamados.AssumirAsync(id, Atual), "Chamado assumido.");

    [HttpPost, Authorize(Roles = Perfis.Tecnico)]
    public Task<IActionResult> Concluir(int id, ConcluirForm form) =>
        ExecutarAsync(id, () => chamados.ConcluirAsync(id, Atual, form.Solucao, form.Minutos!.Value), "Chamado concluído.");

    [HttpPost, Authorize(Roles = Perfis.Tecnico)]
    public Task<IActionResult> Aguardar(int id, AguardarForm form) =>
        ExecutarAsync(id, () => chamados.AguardarClienteAsync(id, Atual, form.Pergunta), "Pergunta enviada. O chamado aguarda o cliente.");

    [HttpPost, Authorize(Roles = Perfis.Tecnico)]
    public Task<IActionResult> Retomar(int id) =>
        ExecutarAsync(id, () => chamados.RetomarAsync(id, Atual), "Atendimento retomado.");

    [HttpPost, Authorize(Roles = Perfis.Tecnico)]
    public Task<IActionResult> Transferir(int id, TransferirForm form) =>
        ExecutarAsync(id, () => chamados.TransferirAsync(id, Atual, form.TecnicoId), "Chamado transferido.");

    [HttpPost]
    public Task<IActionResult> Reabrir(int id, ReabrirForm form) =>
        ExecutarAsync(id, () => chamados.ReabrirAsync(id, Atual, form.Motivo), "Chamado reaberto. Ele voltou para a fila.");

    [HttpPost, RequestSizeLimit(LimiteDoEnvio)]
    public Task<IActionResult> Anexar(int id, IFormFile? arquivo) =>
        ExecutarAsync(id, async () =>
        {
            if (arquivo is null)
                throw new RegraDeNegocioException("Escolha um arquivo.");
            return await chamados.AnexarAsync(id, Atual, arquivo.FileName, await arquivo.LerAsync());
        }, "Arquivo anexado.");

    /// <summary>Sempre baixa, nunca abre como página. Assim, um arquivo não consegue rodar código no site.</summary>
    [Route("Chamados/{id:int}/Anexos/{anexoId:int}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> BaixarAnexo(int id, int anexoId)
    {
        var arquivo = await chamados.BaixarAnexoAsync(id, anexoId, Atual);
        return arquivo is null ? NotFound() : File(arquivo.Conteudo, arquivo.Tipo, arquivo.Nome);
    }

    [HttpPost]
    public Task<IActionResult> Cancelar(int id) =>
        ExecutarAsync(id, () => chamados.CancelarAsync(id, Atual), "Chamado cancelado.");

    [HttpPost]
    public Task<IActionResult> Comentar(int id, ComentarioForm form) =>
        ExecutarAsync(id, () => chamados.ComentarAsync(id, Atual, form.Texto), "Comentário enviado.");

    public async Task<IActionResult> OrdemDeServico(int id)
    {
        var chamado = await chamados.ObterAsync(id, Atual);
        return chamado is { Status: StatusChamado.Concluido } ? View(chamado) : NotFound();
    }

    private async Task PrepararListasAsync()
    {
        if (!Atual.EhTecnico)
            return;
        ViewData["Clientes"] = new SelectList(await clientes.AtivosAsync(), "Key", "Value");
        ViewData["Tecnicos"] = new SelectList(await chamados.ListarTecnicosAsync(), "Key", "Value");
    }

    /// <summary>Executa uma ação da tela de detalhes e volta para ela com a mensagem certa.</summary>
    private async Task<IActionResult> ExecutarAsync(int id, Func<Task<bool>> acao, string sucesso)
    {
        if (!ModelState.IsValid)
        {
            TempData["Erro"] = ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage;
            return RedirectToAction(nameof(Detalhes), new { id });
        }

        try
        {
            if (!await acao())
                return NotFound();
            TempData["Sucesso"] = sucesso;
        }
        catch (RegraDeNegocioException erro)
        {
            TempData["Erro"] = erro.Message;
        }

        return RedirectToAction(nameof(Detalhes), new { id });
    }
}
