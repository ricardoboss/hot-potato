namespace HotPotato.Cli.Deployment;

internal sealed record DeploymentFrame(byte Kind, uint CorrelationId, byte[] Payload);
