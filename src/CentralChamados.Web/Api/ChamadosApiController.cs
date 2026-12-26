using CentralChamados.Web.Dominio;
using CentralChamados.Web.Infra;
using CentralChamados.Web.Models;
using CentralChamados.Web.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentralChamados.Web.Api;

/// <summary>API REST dos chamados. Usa o mesmo serviço das telas, então segue as mesmas regras.</summary>
// O token antifalsificação só faz falta com cookie. A API não aceita cookie, só o token do cabeçalho.
[ApiController, IgnoreAntiforgeryToken]
[Authorize(AuthenticationSchemes = DocumentacaoDaApi.EsquemaDoToken)]
[Tags("Chamados")]
[Route("api/chamados")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class ChamadosApiController(ChamadoService chamados) : ControllerBase
{
    private UsuarioAtual Atual => User.ParaUsuarioAtual();

    /// <summary>Lista os chamados que a pessoa pode ver, com filtro e paginação.</summary>
    [HttpGet]
    public async Task<PaginaDeChamados> Listar([FromQuery] FiltroChamados filtro) =>
        await chamados.ListarAsync(Atual, filtro);

    /// <summary>Mostra um chamado com os comentários, os arquivos e o histórico.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType<ChamadoDetalhe>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChamadoDetalhe>> Obter(int id)
    {
        var chamado = await chamados.ObterAsync(id, Atual);
        return chamado is null ? NotFound() : chamado;
    }

    /// <summary>Abre um chamado. O técnico precisa informar o clienteId.</summary>
    [HttpPost]
    [ProducesResponseType<ChamadoDetalhe>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Abrir(NovoChamadoForm form)
    {
        try
        {
            var id = await chamados.AbrirAsync(Atual, form.Titulo, form.Descricao, form.Prioridade, form.ClienteId, form.Tipo);
            return CreatedAtAction(nameof(Obter), new { id }, await chamados.ObterAsync(id, Atual));
        }
        catch (RegraDeNegocioException erro)
        {
            return Problem(erro.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }

    /// <summary>Corrige título, descrição, tipo de problema e prioridade.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Editar(int id, EditarChamadoForm form) =>
        ExecutarAsync(() => chamados.EditarAsync(id, Atual, form.Titulo, form.Descricao, form.Prioridade, form.Tipo));

    /// <summary>Assume um chamado aberto ou reaberto. Só para técnicos.</summary>
    [HttpPost("{id:int}/assumir"), Authorize(Roles = Perfis.Tecnico)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Assumir(int id) =>
        ExecutarAsync(() => chamados.AssumirAsync(id, Atual));

    /// <summary>Conclui um chamado em andamento. Só para o técnico responsável.</summary>
    [HttpPost("{id:int}/concluir"), Authorize(Roles = Perfis.Tecnico)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Concluir(int id, ConcluirForm form) =>
        ExecutarAsync(() => chamados.ConcluirAsync(id, Atual, form.Solucao, form.Minutos!.Value));

    /// <summary>Cancela um chamado que ainda não foi assumido.</summary>
    [HttpPost("{id:int}/cancelar")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Cancelar(int id) =>
        ExecutarAsync(() => chamados.CancelarAsync(id, Atual));

    /// <summary>Pergunta algo e coloca o chamado aguardando o cliente. Só para o técnico responsável.</summary>
    [HttpPost("{id:int}/aguardar"), Authorize(Roles = Perfis.Tecnico)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Aguardar(int id, AguardarForm form) =>
        ExecutarAsync(() => chamados.AguardarClienteAsync(id, Atual, form.Pergunta));

    /// <summary>Retoma o atendimento sem esperar a resposta. Só para o técnico responsável.</summary>
    [HttpPost("{id:int}/retomar"), Authorize(Roles = Perfis.Tecnico)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Retomar(int id) =>
        ExecutarAsync(() => chamados.RetomarAsync(id, Atual));

    /// <summary>Reabre um chamado encerrado, com o motivo.</summary>
    [HttpPost("{id:int}/reabrir")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Reabrir(int id, ReabrirForm form) =>
        ExecutarAsync(() => chamados.ReabrirAsync(id, Atual, form.Motivo));

    /// <summary>Anexa uma imagem JPG ou PNG, ou um PDF, de até 5 MB.</summary>
    [HttpPost("{id:int}/anexos"), RequestSizeLimit(4 * Anexo.TamanhoMaximo)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Anexar(int id, IFormFile arquivo)
    {
        var conteudo = await arquivo.LerAsync();
        return await ExecutarAsync(() => chamados.AnexarAsync(id, Atual, arquivo.FileName, conteudo));
    }

    /// <summary>Baixa um arquivo do chamado.</summary>
    [HttpGet("{id:int}/anexos/{anexoId:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> BaixarAnexo(int id, int anexoId)
    {
        var arquivo = await chamados.BaixarAnexoAsync(id, anexoId, Atual);
        return arquivo is null ? NotFound() : File(arquivo.Conteudo, arquivo.Tipo, arquivo.Nome);
    }

    /// <summary>Escreve um comentário no chamado.</summary>
    [HttpPost("{id:int}/comentarios")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Comentar(int id, ComentarioForm form) =>
        ExecutarAsync(() => chamados.ComentarAsync(id, Atual, form.Texto));

    /// <summary>204 se deu certo, 404 se não existe para esta pessoa e 409 se uma regra impediu.</summary>
    private async Task<IActionResult> ExecutarAsync(Func<Task<bool>> acao)
    {
        try
        {
            return await acao() ? NoContent() : NotFound();
        }
        catch (RegraDeNegocioException erro)
        {
            return Problem(erro.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }
}
