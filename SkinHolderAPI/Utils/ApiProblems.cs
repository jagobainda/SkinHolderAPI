using Microsoft.AspNetCore.Mvc;

namespace SkinHolderAPI.Utils;

public record ApiError(int Status, string Code, string Title, string? Field = null, string? Message = null);

public static class ApiErrors
{
    public static readonly ApiError UserItemNotFound = new(404, "useritem_not_found", "Posición no encontrada");
    public static readonly ApiError UserItemDuplicate = new(409, "useritem_duplicate", "Ya existe una posición de ese ítem");
    public static readonly ApiError RegistroNotFound = new(404, "registro_not_found", "Registro no encontrado");
    public static readonly ApiError ItemNotFound = new(400, "item_not_found", "El ítem no existe", "itemId", "El ítem no existe en el catálogo.");

    public static ApiError RegistroPreciosInvalid(string message) =>
        new(400, "registro_precios_invalid", "Los precios del registro no son válidos", "precios", message);
}

public static class ApiProblems
{
    public static IActionResult ApiProblem(this ControllerBase controller, ApiError error) =>
        error.Field is null
            ? controller.Problem(statusCode: error.Status, title: error.Title, extensions: AuthHttp.Extensions(error.Code))
            : new ObjectResult(new ValidationProblemDetails(new Dictionary<string, string[]> { [error.Field] = [error.Message ?? error.Title] })
            {
                Status = error.Status,
                Title = error.Title,
                Extensions = AuthHttp.Extensions(error.Code)
            })
            {
                StatusCode = error.Status,
                ContentTypes = { "application/problem+json" }
            };
}
