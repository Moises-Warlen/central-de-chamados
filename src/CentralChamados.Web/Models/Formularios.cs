using System.ComponentModel.DataAnnotations;
using CentralChamados.Web.Dominio;

namespace CentralChamados.Web.Models;

public class EntrarForm
{
    [Display(Name = "E-mail")]
    [Required(ErrorMessage = "Informe o e-mail.")]
    [EmailAddress(ErrorMessage = "E-mail inválido.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Informe a senha.")]
    [DataType(DataType.Password)]
    public string Senha { get; set; } = "";
}

public class EsqueciSenhaForm
{
    [Display(Name = "E-mail")]
    [Required(ErrorMessage = "Informe o e-mail.")]
    [EmailAddress(ErrorMessage = "E-mail inválido.")]
    public string Email { get; set; } = "";
}

public abstract class NovaSenhaForm
{
    [Display(Name = "Nova senha")]
    [Required(ErrorMessage = "Informe a senha.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Use de 8 a 100 caracteres.")]
    [DataType(DataType.Password)]
    public string Senha { get; set; } = "";

    [Display(Name = "Repita a senha")]
    [Compare(nameof(Senha), ErrorMessage = "As senhas não são iguais.")]
    [DataType(DataType.Password)]
    public string ConfirmacaoSenha { get; set; } = "";
}

public class DefinirSenhaForm : NovaSenhaForm
{
    [Required]
    public string Conta { get; set; } = "";

    [Required]
    public string Token { get; set; } = "";
}

public class TrocarSenhaForm : NovaSenhaForm
{
    [Display(Name = "Senha atual")]
    [Required(ErrorMessage = "Informe a senha atual.")]
    [DataType(DataType.Password)]
    public string SenhaAtual { get; set; } = "";
}

public class ConviteForm
{
    [Required(ErrorMessage = "Informe o nome.")]
    [StringLength(100, ErrorMessage = "Use até 100 caracteres no nome.")]
    public string Nome { get; set; } = "";

    [Required(ErrorMessage = "Informe o e-mail.")]
    [EmailAddress(ErrorMessage = "E-mail inválido.")]
    [StringLength(256, ErrorMessage = "Use até 256 caracteres no e-mail.")]
    public string Email { get; set; } = "";
}

public class ClienteForm
{
    [Required(ErrorMessage = "Informe o nome.")]
    [StringLength(120, ErrorMessage = "Use até 120 caracteres.")]
    public string Nome { get; set; } = "";

    [Display(Name = "E-mail")]
    [EmailAddress(ErrorMessage = "E-mail inválido.")]
    [StringLength(256, ErrorMessage = "Use até 256 caracteres.")]
    public string? Email { get; set; }

    [StringLength(30, ErrorMessage = "Use até 30 caracteres.")]
    public string? Telefone { get; set; }

    [Display(Name = "Endereço")]
    [StringLength(300, ErrorMessage = "Use até 300 caracteres.")]
    public string? Endereco { get; set; }

    [Display(Name = "Observações")]
    [StringLength(2000, ErrorMessage = "Use até 2000 caracteres.")]
    public string? Observacoes { get; set; }
}

public class EditarChamadoForm
{
    [Display(Name = "Título")]
    [Required(ErrorMessage = "Informe o título.")]
    [StringLength(120, ErrorMessage = "Use até 120 caracteres.")]
    public string Titulo { get; set; } = "";

    [Display(Name = "O que está acontecendo?")]
    [Required(ErrorMessage = "Descreva o problema.")]
    [StringLength(4000, ErrorMessage = "Use até 4000 caracteres.")]
    public string Descricao { get; set; } = "";

    [EnumDataType(typeof(Prioridade), ErrorMessage = "Escolha uma prioridade.")]
    public Prioridade Prioridade { get; set; } = Prioridade.Media;

    [Display(Name = "Tipo de problema")]
    [EnumDataType(typeof(TipoDeProblema), ErrorMessage = "Escolha um tipo de problema.")]
    public TipoDeProblema Tipo { get; set; } = TipoDeProblema.Outro;
}

/// <summary>Os mesmos campos da edição, mais o cliente, que só o técnico escolhe.</summary>
public class NovoChamadoForm : EditarChamadoForm
{
    [Display(Name = "Cliente")]
    public int? ClienteId { get; set; }
}

public class MensalForm
{
    public int ClienteId { get; set; }
    public DateOnly Mes { get; set; }

    [StringLength(3000, ErrorMessage = "Use até 3000 caracteres.")]
    public string? Recomendacoes { get; set; }
}

public class AguardarForm
{
    [Required(ErrorMessage = "Escreva o que você precisa do cliente.")]
    [StringLength(2000, ErrorMessage = "Use até 2000 caracteres.")]
    public string Pergunta { get; set; } = "";
}

public class ReabrirForm
{
    [Required(ErrorMessage = "Explique por que o chamado precisa ser reaberto.")]
    [StringLength(1000, ErrorMessage = "Use até 1000 caracteres.")]
    public string Motivo { get; set; } = "";
}

public class TransferirForm
{
    [Required(ErrorMessage = "Escolha um técnico.")]
    public string TecnicoId { get; set; } = "";
}

public class ConcluirForm
{
    [Display(Name = "Solução aplicada")]
    [Required(ErrorMessage = "Descreva a solução aplicada.")]
    [StringLength(4000, ErrorMessage = "Use até 4000 caracteres.")]
    public string Solucao { get; set; } = "";

    [Display(Name = "Tempo trabalhado (minutos)")]
    [Required(ErrorMessage = "Informe o tempo trabalhado.")]
    [Range(1, 10000, ErrorMessage = "Informe de 1 a 10000 minutos.")]
    public int? Minutos { get; set; }
}

public class ComentarioForm
{
    [Display(Name = "Novo comentário")]
    [Required(ErrorMessage = "Escreva o comentário.")]
    [StringLength(2000, ErrorMessage = "Use até 2000 caracteres.")]
    public string Texto { get; set; } = "";
}
