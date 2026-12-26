using CentralChamados.Web.Dominio;
using CentralChamados.Web.Models;
using CentralChamados.Web.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentralChamados.Web.Api;

/// <summary>Cadastro de clientes pela API. Só para técnicos.</summary>
[ApiController, IgnoreAntiforgeryToken]
[Authorize(AuthenticationSchemes = DocumentacaoDaApi.EsquemaDoToken, Roles = Perfis.Tecnico)]
[Tags("Clientes")]
[Route("api/clientes")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public class ClientesApiController(ClienteService clientes) : ControllerBase
{
    /// <summary>Lista os clientes, com busca e paginação.</summary>
    [HttpGet]
    public async Task<Pagina<ClienteResumo>> Listar(string? busca, int pagina = 1) =>
        await clientes.ListarAsync(busca, pagina);

    /// <summary>Mostra um cliente.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType<ClienteDetalhe>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClienteDetalhe>> Obter(int id)
    {
        var cliente = await clientes.ObterAsync(id);
        return cliente is null ? NotFound() : cliente;
    }

    /// <summary>Cadastra um cliente.</summary>
    [HttpPost]
    [ProducesResponseType<ClienteDetalhe>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Criar(ClienteForm form)
    {
        var id = await clientes.CriarAsync(form);
        return CreatedAtAction(nameof(Obter), new { id }, await clientes.ObterAsync(id));
    }

    /// <summary>Altera o cadastro.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Editar(int id, ClienteForm form) =>
        await clientes.EditarAsync(id, form) ? NoContent() : NotFound();

    /// <summary>Exclui um cliente que não tem chamados.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Excluir(int id)
    {
        try
        {
            return await clientes.ExcluirAsync(id) ? NoContent() : NotFound();
        }
        catch (RegraDeNegocioException erro)
        {
            return Problem(erro.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }
}
