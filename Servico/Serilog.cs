using AutomateClickerBrielina.Util;
using Serilog;
using System;
using System.IO;

namespace AutomateClickerBrielina.Servico
{
    public class ServicoComSerilog
    {
        public ServicoComSerilog()
        {
            Log.Logger = new LoggerConfiguration()
                .WriteTo.File(
                    Path.Combine(Caminhos.PastaLogs, "log.txt"),
                    rollingInterval: RollingInterval.Day)
                .CreateLogger();

            Log.Information("Aplicação Iniciada.");
        }
    }
}
