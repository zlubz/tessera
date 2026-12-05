using System.Text;
using System.Text.RegularExpressions;

namespace Tessera.Engine.Diagnostics;

/// <summary>
/// Removes personal identifiers from diagnostics text: the user-profile path, the Windows user name inside paths,
/// and the computer name. Tessera never collects window titles or command-line arguments in the first place.
/// </summary>
public static partial class Privacy
{
    public static string Redact(string text, string? userProfile, string? userName, string? machineName)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var sb = new StringBuilder(text);
        if (!string.IsNullOrWhiteSpace(userProfile) && userProfile.Length > 3)
        {
            ReplaceIgnoreCase(sb, userProfile, "%USERPROFILE%");
            ReplaceIgnoreCase(sb, userProfile.Replace("\\", "\\\\"), "%USERPROFILE%"); // JSON-escaped form
        }
        var result = sb.ToString();
        if (!string.IsNullOrWhiteSpace(userName))
        {
            // User name as a path segment anywhere (e.g. D:\Users\zee\..., or JSON-escaped \\Users\\zee\\).
            var name = Regex.Escape(userName);
            result = Regex.Replace(result, $@"(?i)(\\\\?Users\\\\?){name}(?=\\|/|""|\s|$)", "$1<user>");
        }
        if (!string.IsNullOrWhiteSpace(machineName) && machineName.Length >= 3)
            result = Regex.Replace(result, $@"(?i)\b{Regex.Escape(machineName)}\b", "<computer>");
        return result;
    }

    private static void ReplaceIgnoreCase(StringBuilder sb, string find, string replacement)
    {
        var s = sb.ToString();
        int idx = 0;
        var outSb = new StringBuilder();
        while (true)
        {
            int hit = s.IndexOf(find, idx, StringComparison.OrdinalIgnoreCase);
            if (hit < 0) { outSb.Append(s, idx, s.Length - idx); break; }
            outSb.Append(s, idx, hit - idx).Append(replacement);
            idx = hit + find.Length;
        }
        sb.Clear().Append(outSb);
    }
}
