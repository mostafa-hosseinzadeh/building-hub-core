namespace BuildingHub.Deploy;

/// <summary>A failure with a message meant for the operator; the tool prints it and exits with code 1.</summary>
internal sealed class DeployException : Exception
{
    public DeployException(string message) : base(message) { }

    public DeployException(string message, Exception inner) : base(message, inner) { }
}
