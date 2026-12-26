using Microsoft.AspNetCore.Identity;

namespace CentralChamados.Web.Infra;

public class ErrosDoIdentityEmPortugues : IdentityErrorDescriber
{
    // O nome de usuário é o próprio e-mail.
    public override IdentityError DuplicateUserName(string userName) =>
        new() { Code = nameof(DuplicateUserName), Description = "Já existe uma conta com este e-mail." };

    public override IdentityError InvalidUserName(string? userName) =>
        new() { Code = nameof(InvalidUserName), Description = "Este e-mail tem caracteres que não são aceitos." };

    public override IdentityError InvalidToken() =>
        new() { Code = nameof(InvalidToken), Description = "Este link venceu ou já foi usado. Peça um novo." };

    public override IdentityError PasswordMismatch() =>
        new() { Code = nameof(PasswordMismatch), Description = "A senha atual está incorreta." };

    public override IdentityError PasswordTooShort(int length) =>
        new() { Code = nameof(PasswordTooShort), Description = $"A senha precisa ter pelo menos {length} caracteres." };
}
