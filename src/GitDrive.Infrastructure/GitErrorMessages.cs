namespace GitDrive.Infrastructure;

public static class GitErrorMessages
{
    public static string Describe(string operation, string remote, string? username, string error)
    {
        var detail = error.Trim();
        if (detail.Length > 1500) detail = detail[..1500];
        if (operation == "push" && new[] { "quota", "pack exceeds", "file size limit", "repository size limit", "insufficient storage", "GH001" }
            .Any(s => error.Contains(s, StringComparison.OrdinalIgnoreCase)))
            return "Push rejected by a storage or transfer limit. Check provider usage and the largest files in Options → Storage. Local files are retained.";
        var inaccessible = new[] { "repository not found", "authentication failed", "could not read username", "terminal prompts disabled", "authentication has been canceled", "authentication has been cancelled", "returned error: 401", "returned error: 403" }
            .Any(message => error.Contains(message, StringComparison.OrdinalIgnoreCase));
        if (!inaccessible) return $"Git {operation} failed. {detail}";
        var account = string.IsNullOrEmpty(username) ? "Git is using its default saved account." : $"Selected Git account: {username}.";
        var action = GitHubAuthentication.IsSupportedRemote(remote)
            ? "GitHub also returns 'Repository not found' when an account lacks access. Pause syncing, enter the account with access, choose 'Sign in to GitHub…', then resume."
            : Codeberg.Supports(remote) ? "Choose Sign in to Codeberg and verify that the browser account has access."
            : "Check the repository address and sign in with an account that has access using your Git credential tools.";
        return $"Git cannot access the repository. {account} {action}";
    }
}
