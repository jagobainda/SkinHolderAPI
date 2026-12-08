using Npgsql;

namespace SkinHolderAPI.Application.Users;

public static class UserAdminRunner
{
    public static Task<int> CreateUserAsync(IUserAdminLogic logic, string username, TextReader input, Func<string>? readHiddenLine,
        TextWriter output, TextWriter error, CancellationToken cancellationToken = default) =>
        RunAsync(username, input, readHiddenLine, output, error, async (trimmedUsername, password) =>
                await logic.CreateAsync(trimmedUsername, password, cancellationToken) is { } user
                    ? $"Usuario {user.Username} creado con id {user.Userid}."
                    : null,
            "Error: ya existe un usuario con ese nombre.", "Error al crear el usuario", cancellationToken);

    public static Task<int> SetPasswordAsync(IUserAdminLogic logic, string username, TextReader input, Func<string>? readHiddenLine,
        TextWriter output, TextWriter error, CancellationToken cancellationToken = default) =>
        RunAsync(username, input, readHiddenLine, output, error, async (trimmedUsername, password) =>
                await logic.ResetPasswordAsync(trimmedUsername, password, cancellationToken) is { } user
                    ? $"Contraseña de {user.Username} restablecida y sesiones revocadas."
                    : null,
            "Error: no existe ningún usuario con ese nombre.", "Error al restablecer la contraseña", cancellationToken);

    private static async Task<int> RunAsync(string rawUsername, TextReader input, Func<string>? readHiddenLine, TextWriter output,
        TextWriter error, Func<string, string, Task<string?>> execute, string rejectedMessage, string failurePrefix,
        CancellationToken cancellationToken)
    {
        var username = rawUsername.Trim();
        if (UsernameError(username) is { } usernameError) return await FailAsync(error, usernameError);

        var password = await ReadPasswordAsync(input, readHiddenLine, output, error, cancellationToken);
        if (password is null) return 1;
        if (password.Length is < 15 or > 128) return await FailAsync(error, "Error: la contraseña debe tener entre 15 y 128 caracteres.");

        try
        {
            var message = await execute(username, password);
            if (message is null) return await FailAsync(error, rejectedMessage);

            await output.WriteLineAsync(message);
            return 0;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return await FailAsync(error, $"{failurePrefix}: {SafeMessage(ex)}");
        }
    }

    private static string SafeMessage(Exception exception) =>
        (exception.GetBaseException() is PostgresException postgres ? $"{postgres.SqlState}: {postgres.MessageText}" : exception.Message).ReplaceLineEndings(" ");

    private static string? UsernameError(string username) =>
        username.Length is < 1 or > 30 ? "Error: el nombre de usuario debe tener entre 1 y 30 caracteres."
        : username.Any(char.IsControl) ? "Error: el nombre de usuario no puede contener caracteres de control."
        : null;

    private static async Task<string?> ReadPasswordAsync(TextReader input, Func<string>? readHiddenLine, TextWriter output, TextWriter error,
        CancellationToken cancellationToken)
    {
        if (readHiddenLine is null)
        {
            var line = await input.ReadLineAsync(cancellationToken);
            if (line is null) await error.WriteLineAsync("Error: no se ha recibido ninguna contraseña.");
            return line is ['\uFEFF', ..] ? line[1..] : line;
        }

        var password = await PromptAsync(output, "Contraseña: ", readHiddenLine);
        if (password == await PromptAsync(output, "Repite la contraseña: ", readHiddenLine)) return password;

        await error.WriteLineAsync("Error: las contraseñas no coinciden.");
        return null;
    }

    private static async Task<string> PromptAsync(TextWriter output, string prompt, Func<string> readHiddenLine)
    {
        await output.WriteAsync(prompt);
        await output.FlushAsync();
        var value = readHiddenLine();
        await output.WriteLineAsync();
        return value;
    }

    private static async Task<int> FailAsync(TextWriter error, string message)
    {
        await error.WriteLineAsync(message);
        return 1;
    }
}
