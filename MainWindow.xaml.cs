using AutomateClickerBrielina.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading;
using AutoIt;
using AutomateClickerBrielina.Entidades;
using AutomateClickerBrielina.Util;
using System.Runtime.InteropServices;
using AutomateClickerBrielina.Servico;
using System.Reflection;
using Serilog;

namespace AutomateClickerBrielina
{
    /// <summary>
    /// Interação lógica para MainWindow.xam
    /// </summary>
    public partial class MainWindow : Window
    {
        private const int MaxLinhasConsole = 500;
        private static readonly Brush BrushConsole = CriaBrushConsole();

        private ExecucaoCliques execucaoCliques;

        public static CliquesControlador CliquesControlador;
        public static ServicoComSerilog ServicoComSerilog;
        public int PosXVal = 0;
        public int PosYVal = 0;
        public bool SelecionarClique = false;

        public MainWindow()
        {
            InitializeComponent();
            CliquesControlador = new CliquesControlador();
            ServicoComSerilog = new ServicoComSerilog();

            var version = Assembly.GetExecutingAssembly().GetName().Version.ToString();
            versionLbl.Content = "Versão " + version;

            // Ao fechar a janela, interrompe uma execução em andamento.
            Closing += (s, e) =>
            {
                if (execucaoCliques != null)
                    execucaoCliques.Finaliza();
            };
        }

        private static Brush CriaBrushConsole()
        {
            var brush = new SolidColorBrush(Colors.White);
            brush.Freeze();
            return brush;
        }

        #region Botões Cliques
        private void btnInciarClick(object sender, RoutedEventArgs e)
        {
            iniciaCliques(false);
        }

        private void btnLoopClick(object sender, RoutedEventArgs e)
        {
            iniciaCliques(true);
        }

        private void btnGerenciarClick(object sender, RoutedEventArgs e)
        {
            new GerenciaFluxo().Show();
        }
        private void btnStopClick(object sender, RoutedEventArgs e)
        {
            if (execucaoCliques != null)
                execucaoCliques.Finaliza();
        }

        private void btnSavesClick(object sender, RoutedEventArgs e)
        {
            ViewerSaves.Children.Clear();
            SavesModal.Visibility = Visibility.Visible;
            SavesModalFundo.Visibility = Visibility.Visible;
            QtdCliquesInputName.Content = $"{CliquesControlador.Cliques.Count} Cliques";

            List<Save> Saves = JsonUtil.CarregaJsons();
            foreach (var save in Saves)
            {
                StackPanel painel = new StackPanel()
                {
                    Orientation = Orientation.Horizontal,
                    Height = 30,
                    VerticalAlignment = VerticalAlignment.Top,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(5)
                };
                int qtdCliques = save.Sequencia == null ? 0 : save.Sequencia.Count;
                Label saveName = new Label() { Content = save.Nome };
                Label saveQtdCliques = new Label() { Content = qtdCliques + " Cliques" };
                Button btnCarregar = new Button() { Content = "Carregar" };
                btnCarregar.Click += (sd, ev) =>
                {
                    CliquesControlador.Carregar(save.Sequencia);
                    MessageBox.Show($"Save {save.Nome} carregado.");
                    SavesModal.Visibility = Visibility.Hidden;
                    SavesModalFundo.Visibility = Visibility.Hidden;
                };

                Button btnExcluir = new Button() { Content = "Excluir" };
                btnExcluir.Click += (sd, ev) =>
                {
                    Saves.Remove(save);
                    if (JsonUtil.ModifiarJson(Saves))
                        MessageBox.Show($"Save {save.Nome} Excluido.");
                    else
                        MessageBox.Show($"Não foi possível excluir o save {save.Nome}. Veja o log para detalhes.");
                    SavesModal.Visibility = Visibility.Hidden;
                    SavesModalFundo.Visibility = Visibility.Hidden;
                };

                painel.Children.Add(saveName);
                painel.Children.Add(saveQtdCliques);
                painel.Children.Add(btnCarregar);
                painel.Children.Add(btnExcluir);
                ViewerSaves.Children.Add(painel);
            }
        }

        private void btnModalSalvarClick(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(NovoSaveInputName.Text) && CliquesControlador.Cliques.Count > 0)
            {
                List<Save> Saves = JsonUtil.CarregaJsons();
                Saves.Add(new Save() { Nome = NovoSaveInputName.Text, Sequencia = CliquesControlador.Cliques });

                if (!JsonUtil.ModifiarJson(Saves))
                {
                    MessageBox.Show("Não foi possível salvar. Veja o log para detalhes.");
                    return;
                }

                NovoSaveInputName.Text = "";

                SavesModal.Visibility = Visibility.Hidden;
                SavesModalFundo.Visibility = Visibility.Hidden;
            }
            else
            {
                MessageBox.Show($"Nome Obrigatorio e Cliques precisam ser maior que 0.");
            }
        }

        private void btnModalFecharSaves(object sender, RoutedEventArgs e)
        {
            SavesModal.Visibility = Visibility.Hidden;
            SavesModalFundo.Visibility = Visibility.Hidden;
        }

        private void btnTesteClick(object sender, RoutedEventArgs e)
        {
            var prints = CapturaTelas.ListaNomesPrints();
            string ultimo = prints.LastOrDefault();
            if (ultimo == null)
            {
                imprimeConsole("Nenhum print encontrado na pasta Prints.");
                return;
            }

            (bool Existe, int X, int Y) saida = CapturaTelas.ValidaImagem(ultimo);
            if (saida.Existe)
            {
                AutoItX.MouseMove(saida.X, saida.Y);
                AutoItX.MouseClick("Left");
                AutoItX.MouseClick("Left");
                imprimeConsole($"Print encontrado " +
                                $"\nclique realizado em X:{saida.X} Y:{saida.Y}");
            }
            else
            {
                imprimeConsole("Print não encontrado");
            }
        }
        #endregion

        void iniciaCliques(bool loop)
        {
            try
            {
                if (execucaoCliques != null && execucaoCliques.EmExecucao)
                    return;

                Console.Children.Clear();
                imprimeConsole($"--CTRL + ENTER para Parar--");
                execucaoCliques = new ExecucaoCliques() { MainWindow = this };
                execucaoCliques.Inicia(loop, CliquesControlador);
                MonitoraAtalhoParada(execucaoCliques);
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
                MessageBox.Show($"Erro ao iniciar a execução: {ex.Message}");
            }
        }

        /// <summary>
        /// Observa o atalho Ctrl+Enter enquanto a execução está ativa.
        /// Antes era um while vazio (100% de um núcleo) que nunca terminava sozinho;
        /// agora consulta a cada 50 ms e termina junto com a execução.
        /// </summary>
        private async void MonitoraAtalhoParada(ExecucaoCliques execucao)
        {
            try
            {
                while (execucao.EmExecucao)
                {
                    if (IsKeyPressed(VirtualKeyCode.CONTROL) && IsKeyPressed(VirtualKeyCode.RETURN))
                    {
                        imprimeConsole("Comando finalizar enviado.");
                        execucao.Finaliza();
                        return;
                    }

                    await Task.Delay(50);
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
            }
        }

        public void statusBtnsCliques(bool Executando)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                btnIniciar.IsEnabled = !Executando;
                btnLoop.IsEnabled = !Executando;
                btnStop.IsEnabled = Executando;
            }));
        }

        // Adiciona uma linha ao console (somente na thread da interface).
        // Mantém no máximo MaxLinhasConsole linhas: antes o painel crescia sem limite
        // e, em modo loop, ficava cada vez mais pesado.
        private void AdicionaLinhaConsole(string message)
        {
            Console.Children.Add(new Label() { Content = message, Foreground = BrushConsole });
            while (Console.Children.Count > MaxLinhasConsole)
                Console.Children.RemoveAt(0);
            ScrollConsole.ScrollToEnd();
        }

        // BeginInvoke (assíncrono): a thread de cliques não fica esperando a interface desenhar.
        public void imprimeConsole(string message)
        {
            Dispatcher.BeginInvoke(new Action(() => AdicionaLinhaConsole(message)));
        }

        public void imprimeContadorConsole(string Tipo, int tentativaAtual, int TentativaMax)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                // A partir da 2ª tentativa, substitui a linha do contador anterior.
                if (tentativaAtual != 2 && Console.Children.Count > 0)
                    Console.Children.RemoveAt(Console.Children.Count - 1);

                AdicionaLinhaConsole($"Clique {Tipo} tentativa: {tentativaAtual}/{TentativaMax}");
            }));
        }

        #region Validação teclas para Atalhos
        static bool IsKeyPressed(VirtualKeyCode keyCode)
        {
            return (GetAsyncKeyState(keyCode) & 0x8000) != 0;
        }

        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(VirtualKeyCode vKey);

        public enum VirtualKeyCode : int
        {
            CONTROL = 0x11,
            RETURN = 0x0D,
        }
        #endregion
    }
}
