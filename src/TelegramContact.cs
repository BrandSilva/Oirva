using System.Text.Json;
using System.Text.RegularExpressions;

namespace Oirva;

sealed record UserRow(long Id, string Label)
{
    public override string ToString() => Label;
}

sealed partial class Profile
{
    static string Clean(string? value) => string.Join(" ", (value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    static string Field(JsonElement data, string key) =>
        data.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.String ? Clean(field.GetString()) : "";

    public string Contact(long id)
    {
        var data = Contacts.GetValueOrDefault(id.ToString());
        string name = "", alias = "";
        if (data.ValueKind == JsonValueKind.Object)
        {
            name = Clean(Field(data, "first_name") + " " + Field(data, "last_name"));
            alias = Field(data, "username");
        }
        else if (data.ValueKind == JsonValueKind.String)
        {
            var match = Regex.Match(data.GetString()!, @"</\w+>\s*(?:@(?<alias>\w+)\s*)?\((?<name>.*)\)\s*$", RegexOptions.Singleline);
            name = Clean(System.Net.WebUtility.HtmlDecode(match.Groups["name"].Value));
            alias = match.Groups["alias"].Value;
        }
        if (name.Length == 0) name = "Sin nombre";
        if (alias.Length > 0) name += $"  @{alias}";
        return $"{name}  ·  ID {id}";
    }

    public void Remember(long id, JsonElement user)
    {
        var first = Field(user, "first_name");
        if (first.Length == 0) return;
        Contacts[id.ToString()] = JsonSerializer.SerializeToElement(new
        {
            first_name = first,
            last_name = Field(user, "last_name"),
            username = Field(user, "username")
        });
    }

    public string Group(string title, HashSet<long> ids) =>
        $"{title} ({ids.Count})" + (ids.Count == 0 ? "" : "\n" + string.Join("\n", ids.Select(Contact)));

    public string UserList() => string.Join("\n\n", Group("Administradores", Admins), Group("Pendientes", Pending),
        Group("Verificados", Verified), Group("Adicionales", Extra));
}
