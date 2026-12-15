using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace AutomateClickerBrielina
{
    /// <summary>
    /// Interação lógica para App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnExit(ExitEventArgs e)
        {
            // Garante que as últimas linhas do log sejam gravadas em disco.
            Serilog.Log.CloseAndFlush();
            base.OnExit(e);
        }
    }
}
