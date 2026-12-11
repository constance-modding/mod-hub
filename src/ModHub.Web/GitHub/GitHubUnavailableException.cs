namespace ModHub.Web.GitHub;

public sealed class GitHubUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
