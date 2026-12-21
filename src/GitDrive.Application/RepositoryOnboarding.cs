namespace GitDrive.Application;

public sealed record HostedAccount(string Provider, string Username, long Id);
public sealed record RepositoryCreationRequest(string Name, bool IsPrivate = true);
public sealed record CreatedRepository(string RemoteUrl, HostedAccount Account, bool IsPrivate);
public sealed record BrowserSignInPrompt(string VerificationUrl, string? Code = null);

public interface IRepositoryProvisioner
{
    Task<HostedAccount> SignInAsync(string provider, IProgress<BrowserSignInPrompt>? progress, CancellationToken cancellationToken);
    Task<CreatedRepository> CreateAsync(HostedAccount account, RepositoryCreationRequest request, CancellationToken cancellationToken);
}
