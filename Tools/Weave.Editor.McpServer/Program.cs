#nullable enable

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Weave.Editor.Automation.Contracts;

namespace Weave.Editor.McpServer
{
    internal static class Program
    {
        private static async Task<int> Main(string[] arguments)
        {
            var projectRoot = arguments.Length == 2 && string.Equals(arguments[0], "--project", StringComparison.Ordinal) ? arguments[1] : Directory.GetCurrentDirectory();
            if (arguments.Length == 2 && string.Equals(arguments[0], "--verify-wrong-token", StringComparison.Ordinal))
            {
                await NamedPipeEditorTransport.VerifyWrongTokenRejectedAsync(arguments[1], CancellationToken.None);
                return 0;
            }
            if (arguments.Length == 2 && string.Equals(arguments[0], "--verify-session-boundaries", StringComparison.Ordinal))
            {
                await NamedPipeEditorTransport.VerifySessionBoundariesAsync(arguments[1], CancellationToken.None);
                return 0;
            }
            await new McpProtocolHost(NamedPipeEditorTransport.ConnectToProject(projectRoot)).RunAsync(Console.In, Console.Out, CancellationToken.None);
            return 0;
        }
    }
}
