using System.Security.Claims;
using DominioDeLaSierra.Api.Security;
using DominioDeLaSierra.Application.Admin;
using DominioDeLaSierra.Application.Common;
using DominioDeLaSierra.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DominioDeLaSierra.Api.Pages.Admin.Users;

// TODO: cambiar el rol, desactivar un usuario o cambiar su contraseña no invalida las cookies
// ya emitidas. No hay SecurityStamp ni revocación de sesiones en esta fase.
[Authorize(Policy = AdminAuthOptions.UserManagementPolicy)]
public sealed class UsersModel(IAdminUserManagement users) : PageModel
{
    private readonly PasswordHasher<AdminUserAuth> passwordHasher = new();

    public IReadOnlyList<AdminUserListItem> Items { get; private set; } = [];

    [BindProperty]
    public CreateUserForm CreateInput { get; set; } = new();

    [BindProperty]
    public Guid UserId { get; set; }

    [BindProperty]
    public AdminRole Role { get; set; }

    [BindProperty]
    public bool Active { get; set; }

    [BindProperty]
    public string NewPassword { get; set; } = string.Empty;

    [BindProperty(SupportsGet = true, Name = "userQuery")]
    public string? UserQuery { get; set; }

    [BindProperty(SupportsGet = true, Name = "userRole")]
    public string? UserRole { get; set; }

    [BindProperty(SupportsGet = true, Name = "userActive")]
    public string? UserActive { get; set; }

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (RejectUnlessAdministrator() is { } denied)
        {
            return denied;
        }

        await LoadAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnGetRowsAsync(CancellationToken cancellationToken)
    {
        if (RejectUnlessAdministrator() is { } denied)
        {
            return denied;
        }

        await LoadAsync(cancellationToken);
        return Partial("_UserFragment", this);
    }

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken cancellationToken)
    {
        if (RejectUnlessAdministrator() is { } denied)
        {
            return denied;
        }

        if (!AdminPostedValues.TryReadRole(ModelState, "CreateInput.Role", out var role))
        {
            ErrorMessage = "El rol no es válido.";
            return BackToList();
        }

        try
        {
            var username = AdminAccountRules.NormalizeUsername(CreateInput.Username);
            var displayName = AdminAccountRules.NormalizeDisplayName(CreateInput.DisplayName);
            AdminAccountRules.EnsureNewPassword(CreateInput.Password);
            var passwordHash = passwordHasher.HashPassword(null!, CreateInput.Password);
            await users.CreateAsync(
                username,
                passwordHash,
                displayName,
                role,
                DateTimeOffset.UtcNow,
                cancellationToken);
            StatusMessage = "Usuario creado correctamente.";
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            ErrorMessage = exception.Message;
        }

        return BackToList();
    }

    public async Task<IActionResult> OnPostChangeRoleAsync(CancellationToken cancellationToken)
    {
        if (RejectUnlessAdministrator() is { } denied)
        {
            return denied;
        }

        if (!AdminPostedValues.TryReadGuid(ModelState, nameof(UserId), UserId, out var userId))
        {
            ErrorMessage = "El usuario no es válido.";
            return BackToList();
        }

        if (!AdminPostedValues.TryReadRole(ModelState, nameof(Role), out var role))
        {
            ErrorMessage = "El rol no es válido.";
            return BackToList();
        }

        try
        {
            await users.ChangeRoleAsync(CurrentActorId(), userId, role, cancellationToken);
            StatusMessage = "Usuario actualizado correctamente.";
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            ErrorMessage = exception.Message;
        }

        return BackToList();
    }

    public async Task<IActionResult> OnPostSetActiveAsync(CancellationToken cancellationToken)
    {
        if (RejectUnlessAdministrator() is { } denied)
        {
            return denied;
        }

        if (!AdminPostedValues.TryReadGuid(ModelState, nameof(UserId), UserId, out var userId))
        {
            ErrorMessage = "El usuario no es válido.";
            return BackToList();
        }

        if (!AdminPostedValues.TryReadBool(ModelState, nameof(Active), out var active))
        {
            ErrorMessage = "No se ha podido actualizar el estado del usuario.";
            return BackToList();
        }

        try
        {
            await users.SetActiveAsync(CurrentActorId(), userId, active, cancellationToken);
            StatusMessage = active ? "Usuario activado." : "Usuario desactivado.";
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            ErrorMessage = exception.Message;
        }

        return BackToList();
    }

    public async Task<IActionResult> OnPostChangePasswordAsync(CancellationToken cancellationToken)
    {
        if (RejectUnlessAdministrator() is { } denied)
        {
            return denied;
        }

        if (!AdminPostedValues.TryReadGuid(ModelState, nameof(UserId), UserId, out var userId))
        {
            ErrorMessage = "El usuario no es válido.";
            return BackToList();
        }

        if (AdminPostedValues.HasBindingError(ModelState, nameof(NewPassword)))
        {
            ErrorMessage = "La contraseña no es válida.";
            return BackToList();
        }

        try
        {
            AdminAccountRules.EnsureNewPassword(NewPassword);
            var passwordHash = passwordHasher.HashPassword(null!, NewPassword);
            await users.ChangePasswordHashAsync(userId, passwordHash, cancellationToken);
            StatusMessage = "Contraseña actualizada.";
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            ErrorMessage = exception.Message;
        }

        return BackToList();
    }

    private IActionResult BackToList()
    {
        return RedirectToPage(new
        {
            userQuery = string.IsNullOrWhiteSpace(UserQuery) ? null : UserQuery.Trim(),
            userRole = string.IsNullOrWhiteSpace(UserRole) ? null : UserRole.Trim(),
            userActive = string.IsNullOrWhiteSpace(UserActive) ? null : UserActive.Trim()
        });
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var all = await users.ListAsync(cancellationToken);
        IEnumerable<AdminUserListItem> filtered = all;
        var text = UserQuery?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            filtered = filtered.Where(item =>
                item.Username.Contains(text, StringComparison.OrdinalIgnoreCase)
                || item.DisplayName.Contains(text, StringComparison.OrdinalIgnoreCase));
        }

        if (Enum.TryParse<AdminRole>(UserRole, ignoreCase: true, out var role) && Enum.IsDefined(role))
        {
            filtered = filtered.Where(item => item.Role == role);
        }

        if (string.Equals(UserActive, "true", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(item => item.Active);
        }
        else if (string.Equals(UserActive, "false", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(item => !item.Active);
        }

        Items = filtered.ToArray();
    }

    private IActionResult? RejectUnlessAdministrator()
    {
        if (User.IsInRole(nameof(AdminRole.Administrator)))
        {
            return null;
        }

        return Redirect("/admin");
    }

    private Guid CurrentActorId()
    {
        var value = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(value, out var actorId))
        {
            throw new InvalidOperationException("La sesión no es válida.");
        }

        return actorId;
    }

    public sealed class CreateUserForm
    {
        public string Username { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public AdminRole Role { get; set; } = AdminRole.Viewer;
    }
}
