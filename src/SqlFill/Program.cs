using System.Text;
using Microsoft.Extensions.DependencyInjection;
using SqlFill;
using SqlFill.Cli;

// UTF-8 both ways, so non-English text in SQL survives pipes and the console.
try
{
    Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    Console.InputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
}
catch (IOException)
{
    // No console attached; the defaults are fine.
}

using var services = new ServiceCollection()
    .AddSqlFill()
    .AddSqlFillCli()
    .BuildServiceProvider();

return services.GetRequiredService<CliApp>().Run(args);
