using Echotools.ReleaseTool.Cli;

namespace Echotools.ReleaseTool.Commands;

internal interface ICommand
{
    string Name { get; }

    IReadOnlyCollection<string> Options { get; }

    Task<int> RunAsync(CommandArguments arguments, CancellationToken cancellationToken);
}
