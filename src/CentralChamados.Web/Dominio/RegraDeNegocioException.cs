namespace CentralChamados.Web.Dominio;

/// <summary>Uma regra do sistema foi violada. A mensagem pode ser mostrada ao usuário.</summary>
public class RegraDeNegocioException(string mensagem) : Exception(mensagem);
