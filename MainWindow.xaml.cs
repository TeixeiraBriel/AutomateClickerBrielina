using AutoIt;
using AutomateClickerBrielina.Controls;
using AutomateClickerBrielina.Entidades;
using AutomateClickerBrielina.Enums;
using AutomateClickerBrielina.Servico;
using AutomateClickerBrielina.Util;
using Serilog;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AutomateClickerBrielina
{
    /// <summary>
    /// Item exibido na lista do fluxo (um "cartão" por clique).
    /// </summary>
    public class CliqueItemVM : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public Clique Clique { get; private set; }
        public int Indice { get; private set; }
        public string Titulo { get; private set; }
        public string Detalhe { get; private set; }
        public string TipoSigla { get; private set; }
        public ImageSource Miniatura { get; private set; }
        public Visibility MiniaturaVisivel { get; private set; }
        public Visibility SiglaVisivel { get; private set; }

        private bool _isAtual;
        public bool IsAtual
        {
            get { return _isAtual; }
            set
            {
                if (_isAtual == value)
                    return;

                _isAtual = value;
                PropertyChangedEventHandler handler = PropertyChanged;
                if (handler != null)
                    handler(this, new PropertyChangedEventArgs("IsAtual"));
            }
        }

        public CliqueItemVM(Clique clique, int indice)
        {
            Clique = clique;
            Indice = indice;

            bool imagem = clique.Tipo == TipoCliqueEnum.Imagem;
            TipoSigla = imagem ? "IMG" : "POS";

            string aviso = string.Empty;
            if (imagem)
            {
                Titulo = string.IsNullOrEmpty(clique.FileName)
                    ? "(sem imagem)"
                    : Path.GetFileNameWithoutExtension(clique.FileName);
                Miniatura = CarregaMiniatura(clique.FileName);
                if (Miniatura == null)
                    aviso = "  •  ⚠ arquivo não encontrado";
            }
            else
            {
                Titulo = "Posição  X: " + clique.posX + "   Y: " + clique.posY;
            }

            MiniaturaVisivel = Miniatura != null ? Visibility.Visible : Visibility.Collapsed;
            SiglaVisivel = Miniatura != null ? Visibility.Collapsed : Visibility.Visible;

            var partes = new List<string>();
            partes.Add(clique.qtdCliques + (clique.qtdCliques == 1 ? " clique" : " cliques"));
            if (clique.TempoIntervalo > 0) partes.Add("intervalo " + clique.TempoIntervalo + "s");
            if (clique.PreSleep > 0) partes.Add("antes " + clique.PreSleep + "s");
            if (clique.PosSleep > 0) partes.Add("depois " + clique.PosSleep + "s");
            Detalhe = string.Join("  •  ", partes) + aviso;
        }

        private static ImageSource CarregaMiniatura(string fileName)
        {
            try
            {
                string caminho = Caminhos.ResolveImagem(fileName);
                if (string.IsNullOrEmpty(caminho) || !File.Exists(caminho))
                    return null;

                BitmapImage bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bi.DecodePixelHeight = 80;
                bi.UriSource = new Uri(caminho, UriKind.Absolute);
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
                return null;
            }
        }
    }

    /// <summary>
    /// Janela única: fluxo de cliques, editor lateral, log e saves.
    /// </summary>
    public partial class MainWindow : Window
    {
        private enum ModoEditor { Nenhum, Novo, Editar }

        private const int MaxLinhasConsole = 500;

        public static CliquesControlador CliquesControlador;
        public static ServicoComSerilog ServicoComSerilog;

        private ExecucaoCliques execucaoCliques;
        private readonly ObservableCollection<CliqueItemVM> _itens = new ObservableCollection<CliqueItemVM>();
        private bool _carregado;
        private bool _suprimeSelecao;

        // Estado do editor
        private ModoEditor _modo = ModoEditor.Nenhum;
        private Clique _editando;
        private Clique _refInsercao;
        private bool _posDefinida;
        private int _posX;
        private int _posY;
        private System.Drawing.Bitmap _printPendente;
        private string _arquivoExistente;

        // Saves
        private List<Save> _saves = new List<Save>();

        // Janela
        private WindowState _estadoAntes = WindowState.Normal;
        private bool _minimizadoPelaExecucao;

        // Cores do log (resolvidas uma vez)
        private Brush _bTexto, _bMudo, _bAcento, _bSucesso, _bAviso, _bPerigo;

        public MainWindow()
        {
            InitializeComponent();

            CliquesControlador = new CliquesControlador();
            ServicoComSerilog = new ServicoComSerilog();

            _bTexto = (Brush)FindResource("TextoBrush");
            _bMudo = (Brush)FindResource("TextoMudoBrush");
            _bAcento = (Brush)FindResource("AcentoBrush");
            _bSucesso = (Brush)FindResource("SucessoBrush");
            _bAviso = (Brush)FindResource("AvisoBrush");
            _bPerigo = (Brush)FindResource("PerigoBrush");

            ListaFluxo.ItemsSource = _itens;
            RecarregaFluxo();
            AtualizaSecoes();

            versionLbl.Text = "Versão " + Assembly.GetExecutingAssembly().GetName().Version;

            // Barra de título escura (Windows 10/11); em versões antigas é simplesmente ignorada.
            SourceInitialized += (s, e) => AplicaTituloEscuro();

            // Ao fechar a janela, interrompe uma execução em andamento.
            Closing += (s, e) =>
            {
                if (execucaoCliques != null)
                    execucaoCliques.Finaliza();
            };

            PreviewKeyDown += Janela_PreviewKeyDown;
            StateChanged += (s, e) => AjustaMargemMaximizada();

            _carregado = true;
        }

        #region Cabeçalho: executar / parar
        private void btnInciarClick(object sender, RoutedEventArgs e)
        {
            iniciaCliques(false);
        }

        private void btnLoopClick(object sender, RoutedEventArgs e)
        {
            iniciaCliques(true);
        }

        private void btnStopClick(object sender, RoutedEventArgs e)
        {
            if (execucaoCliques != null)
                execucaoCliques.Finaliza();
        }

        private void iniciaCliques(bool loop)
        {
            try
            {
                if (execucaoCliques != null && execucaoCliques.EmExecucao)
                    return;

                if (CliquesControlador.Cliques.Count == 0)
                {
                    imprimeConsole("Fluxo vazio: adicione ao menos um clique.");
                    return;
                }

                FechaEditor();
                ConsolePanel.Children.Clear();
                imprimeConsole("Ctrl + Enter para parar");

                if (chkMinimizar.IsChecked == true)
                {
                    _estadoAntes = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
                    _minimizadoPelaExecucao = true;
                    WindowState = WindowState.Minimized;
                }

                execucaoCliques = new ExecucaoCliques() { MainWindow = this };
                execucaoCliques.Inicia(loop, CliquesControlador);
                MonitoraAtalhoParada(execucaoCliques);
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
                MessageBox.Show(this, "Erro ao iniciar a execução: " + ex.Message);
            }
        }

        /// <summary>
        /// Observa Ctrl+Enter enquanto a execução está ativa (consulta a cada 50 ms).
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

        // Chamado pela execução (qualquer thread).
        public void statusBtnsCliques(bool executando)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                btnIniciar.IsEnabled = !executando;
                btnLoop.IsEnabled = !executando;
                btnSaves.IsEnabled = !executando;
                btnStop.IsEnabled = executando;
                chkMinimizar.IsEnabled = !executando;
                AreaEdicao.IsEnabled = !executando;
                PainelLateral.IsEnabled = !executando;

                statusDot.Fill = executando ? _bAviso : _bSucesso;
                statusTxt.Text = executando ? "Executando…  Ctrl+Enter para parar" : "Pronto";

                if (!executando)
                {
                    MarcaAtual(-1);

                    if (_minimizadoPelaExecucao)
                    {
                        _minimizadoPelaExecucao = false;
                        WindowState = _estadoAntes;
                        Activate();
                    }
                }
            }));
        }

        // Chamado pela execução: destaca no fluxo o clique em andamento (id < 0 limpa).
        public void marcaCliqueAtual(int id)
        {
            Dispatcher.BeginInvoke(new Action(() => MarcaAtual(id)));
        }

        private void MarcaAtual(int id)
        {
            CliqueItemVM atual = null;
            foreach (CliqueItemVM vm in _itens)
            {
                bool ehAtual = id >= 0 && vm.Clique.Id == id;
                vm.IsAtual = ehAtual;
                if (ehAtual)
                    atual = vm;
            }

            if (atual != null)
                ListaFluxo.ScrollIntoView(atual);
        }
        #endregion

        #region Fluxo (lista)
        private void RecarregaFluxo(Clique manterSelecionado = null)
        {
            _suprimeSelecao = true;
            try
            {
                _itens.Clear();
                List<Clique> lista = CliquesControlador.Cliques;
                for (int i = 0; i < lista.Count; i++)
                    _itens.Add(new CliqueItemVM(lista[i], i + 1));

                int total = lista.Count;
                flowCountLbl.Text = total == 1 ? "1 clique" : total + " cliques";
                vazioLbl.Visibility = total == 0 ? Visibility.Visible : Visibility.Collapsed;

                if (manterSelecionado != null)
                    ListaFluxo.SelectedItem = _itens.FirstOrDefault(v => ReferenceEquals(v.Clique, manterSelecionado));
            }
            finally
            {
                _suprimeSelecao = false;
            }
        }

        private void ListaFluxo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suprimeSelecao)
                return;

            CliqueItemVM vm = ListaFluxo.SelectedItem as CliqueItemVM;
            if (vm != null)
                AbreEditorEdicao(vm.Clique);
            else if (_modo == ModoEditor.Editar)
                FechaEditor();
        }

        private static CliqueItemVM VmDe(object sender)
        {
            FrameworkElement elemento = sender as FrameworkElement;
            return elemento == null ? null : elemento.DataContext as CliqueItemVM;
        }

        private void ItemSubir_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            MoverItem(VmDe(sender), -1);
        }

        private void ItemDescer_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            MoverItem(VmDe(sender), 1);
        }

        private void MoverItem(CliqueItemVM vm, int delta)
        {
            if (vm == null)
                return;

            List<Clique> lista = CliquesControlador.Cliques;
            int i = lista.IndexOf(vm.Clique);
            int j = i + delta;
            if (i < 0 || j < 0 || j >= lista.Count)
                return;

            lista.RemoveAt(i);
            lista.Insert(j, vm.Clique);
            RecarregaFluxo(_editando);
        }

        private void ItemRemover_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            CliqueItemVM vm = VmDe(sender);
            if (vm == null)
                return;

            bool eraOEditado = ReferenceEquals(vm.Clique, _editando);
            if (ReferenceEquals(vm.Clique, _refInsercao))
                _refInsercao = null;

            CliquesControlador.Remove(vm.Clique);

            if (eraOEditado)
            {
                FechaEditor();
                RecarregaFluxo();
            }
            else
            {
                RecarregaFluxo(_editando);
            }
        }

        // Testa um clique isolado. A janela é minimizada para não cobrir (nem ser confundida
        // com) o alvo, e volta ao final.
        private async void ItemTestar_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            CliqueItemVM vm = VmDe(sender);
            if (vm == null)
                return;

            Clique clique = vm.Clique;
            _estadoAntes = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
            WindowState = WindowState.Minimized;

            try
            {
                await Task.Delay(400);

                int x = clique.posX;
                int y = clique.posY;
                bool achou = true;

                if (clique.Tipo == TipoCliqueEnum.Imagem)
                {
                    var resultado = await Task.Run(() => CapturaTelas.ValidaImagem(clique.FileName));
                    achou = resultado.Existe;
                    x = resultado.X;
                    y = resultado.Y;
                }

                if (achou)
                {
                    AutoItX.MouseMove(x, y);
                    AutoItX.MouseClick("LEFT");
                    imprimeConsole("Teste: clique em X:" + x + " Y:" + y);
                }
                else
                {
                    imprimeConsole("Teste: imagem não encontrada.");
                    //imprimeConsole("    melhor correspondência: " + CapturaTelas.UltimoScore.ToString("F2") + " (mínimo 0,80)");
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
                imprimeConsole("Erro no teste: " + ex.Message);
            }
            finally
            {
                WindowState = _estadoAntes;
                Activate();
            }
        }
        #endregion

        #region Editor
        private void AdicionarPosicao_Click(object sender, RoutedEventArgs e)
        {
            IniciaNovo(TipoCliqueEnum.Posicional);
        }

        private void AdicionarImagem_Click(object sender, RoutedEventArgs e)
        {
            IniciaNovo(TipoCliqueEnum.Imagem);
        }

        private void IniciaNovo(TipoCliqueEnum tipo)
        {
            CliqueItemVM selecionado = ListaFluxo.SelectedItem as CliqueItemVM;
            Clique referencia = selecionado != null ? selecionado.Clique : _refInsercao;

            LimpaEstadoEditor();
            _modo = ModoEditor.Novo;
            _editando = null;
            _refInsercao = referencia;

            _suprimeSelecao = true;
            ListaFluxo.SelectedItem = null;
            _suprimeSelecao = false;

            editorTitulo.Text = "Novo clique";
            editorSubtitulo.Text = tipo == TipoCliqueEnum.Imagem
                ? "Capture uma região da tela: o app vai procurá-la e clicar no centro."
                : "Escolha o ponto da tela onde o clique será feito.";

            rbTipoPos.IsEnabled = true;
            rbTipoImg.IsEnabled = true;
            rbTipoPos.IsChecked = tipo == TipoCliqueEnum.Posicional;
            rbTipoImg.IsChecked = tipo == TipoCliqueEnum.Imagem;
            AtualizaSecoes();

            txtQtd.Text = "1";
            txtIntervalo.Text = "0";
            txtPre.Text = "0";
            txtPos.Text = "0";

            secInserir.Visibility = _refInsercao != null ? Visibility.Visible : Visibility.Collapsed;
            rbInsFim.IsChecked = true;
            btnSalvarEditor.Content = "Adicionar ao fluxo";

            MostraEditor();
        }

        private void AbreEditorEdicao(Clique clique)
        {
            LimpaEstadoEditor();
            _modo = ModoEditor.Editar;
            _editando = clique;
            _refInsercao = null;

            bool imagem = clique.Tipo == TipoCliqueEnum.Imagem;

            editorTitulo.Text = "Editar clique";
            editorSubtitulo.Text = imagem ? "Imagem procurada na tela." : "Ponto fixo da tela.";

            rbTipoPos.IsChecked = !imagem;
            rbTipoImg.IsChecked = imagem;
            rbTipoPos.IsEnabled = false;   // o tipo não muda depois de criado
            rbTipoImg.IsEnabled = false;
            AtualizaSecoes();

            txtQtd.Text = clique.qtdCliques.ToString();
            txtIntervalo.Text = clique.TempoIntervalo.ToString();
            txtPre.Text = clique.PreSleep.ToString();
            txtPos.Text = clique.PosSleep.ToString();

            if (imagem)
            {
                _arquivoExistente = clique.FileName;
                txtNomeImagem.Text = string.IsNullOrEmpty(clique.FileName)
                    ? string.Empty
                    : Path.GetFileNameWithoutExtension(clique.FileName);
                CarregaPreview(Caminhos.ResolveImagem(clique.FileName));
            }
            else
            {
                _posX = clique.posX;
                _posY = clique.posY;
                _posDefinida = true;
                AtualizaPosLbl();
            }

            AtualizaNomeHabilitado();
            secInserir.Visibility = Visibility.Collapsed;
            btnSalvarEditor.Content = "Salvar alterações";

            MostraEditor();
        }

        private void MostraEditor()
        {
            PainelVazio.Visibility = Visibility.Collapsed;
            PainelEditor.Visibility = Visibility.Visible;
            PainelEditor.ScrollToTop();
        }

        private void FechaEditor()
        {
            LimpaEstadoEditor();
            _modo = ModoEditor.Nenhum;
            _editando = null;
            _refInsercao = null;

            PainelEditor.Visibility = Visibility.Collapsed;
            PainelVazio.Visibility = Visibility.Visible;

            _suprimeSelecao = true;
            ListaFluxo.SelectedItem = null;
            _suprimeSelecao = false;
        }

        private void LimpaEstadoEditor()
        {
            if (_printPendente != null)
            {
                _printPendente.Dispose();
                _printPendente = null;
            }

            _arquivoExistente = null;
            _posDefinida = false;
            _posX = 0;
            _posY = 0;

            imgPreview.Source = null;
            txtNomeImagem.Text = string.Empty;
            editorErro.Visibility = Visibility.Collapsed;

            AtualizaPosLbl();
            AtualizaPreviewVazio();
            AtualizaNomeHabilitado();
        }

        private void CancelarEditor_Click(object sender, RoutedEventArgs e)
        {
            FechaEditor();
        }

        private void TipoEditorAlterado(object sender, RoutedEventArgs e)
        {
            if (!_carregado)
                return;

            AtualizaSecoes();
        }

        private void AtualizaSecoes()
        {
            if (secPosicao == null || secImagem == null)
                return;

            bool imagem = rbTipoImg.IsChecked == true;
            secPosicao.Visibility = imagem ? Visibility.Collapsed : Visibility.Visible;
            secImagem.Visibility = imagem ? Visibility.Visible : Visibility.Collapsed;
        }

        private void AtualizaPosLbl()
        {
            posLbl.Text = _posDefinida
                ? "X: " + _posX + "     Y: " + _posY
                : "Nenhuma posição selecionada";
            btnSelecionarPosicao.Content = _posDefinida ? "Alterar posição" : "Selecionar na tela";
        }

        private void AtualizaPreviewVazio()
        {
            imgVazio.Visibility = imgPreview.Source == null ? Visibility.Visible : Visibility.Collapsed;
        }

        private void AtualizaNomeHabilitado()
        {
            // O nome só vale para uma imagem nova (capturada). Arquivo já existente mantém o nome.
            txtNomeImagem.IsEnabled = _printPendente != null;
        }

        private void MostraErro(string mensagem)
        {
            editorErro.Text = mensagem;
            editorErro.Visibility = Visibility.Visible;
        }

        private void Numerico_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = e.Text.Any(c => !char.IsDigit(c));
        }

        // ---- Captura de posição / imagem (a janela é minimizada enquanto a tela de seleção está aberta)
        private async void SelecionarPosicao_Click(object sender, RoutedEventArgs e)
        {
            await EscondeJanelaAsync();

            Transparente.SelecionarPosicao(
                (x, y) =>
                {
                    _posX = x;
                    _posY = y;
                    _posDefinida = true;
                    AtualizaPosLbl();
                    RestauraJanela();
                },
                RestauraJanela);
        }

        private async void CapturarImagem_Click(object sender, RoutedEventArgs e)
        {
            await EscondeJanelaAsync();

            Transparente.CapturarRegiao(
                bitmap =>
                {
                    DefinePrintPendente(bitmap);
                    RestauraJanela();
                },
                RestauraJanela);
        }

        private async Task EscondeJanelaAsync()
        {
            _estadoAntes = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
            WindowState = WindowState.Minimized;
            await Task.Delay(400);   // espera a animação de minimizar terminar antes de fotografar a tela
        }

        private void RestauraJanela()
        {
            WindowState = _estadoAntes;
            Activate();
        }

        private void DefinePrintPendente(System.Drawing.Bitmap bitmap)
        {
            if (_printPendente != null)
                _printPendente.Dispose();

            _printPendente = bitmap;
            _arquivoExistente = null;

            imgPreview.Source = BitmapParaImageSource(bitmap);
            AtualizaPreviewVazio();

            if (string.IsNullOrWhiteSpace(txtNomeImagem.Text))
                txtNomeImagem.Text = "print_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");

            AtualizaNomeHabilitado();
        }

        private void CarregarImagem_Click(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(Caminhos.PastaPrints);

            var dialogo = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Imagens PNG (*.png)|*.png|Todas as imagens|*.png;*.jpg;*.jpeg;*.bmp",
                InitialDirectory = Caminhos.PastaPrints
            };

            if (dialogo.ShowDialog(this) != true)
                return;

            try
            {
                if (_printPendente != null)
                {
                    _printPendente.Dispose();
                    _printPendente = null;
                }

                // Dentro da pasta do app guarda caminho relativo; fora dela, absoluto.
                _arquivoExistente = Caminhos.ParaRelativo(dialogo.FileName);
                txtNomeImagem.Text = Path.GetFileNameWithoutExtension(dialogo.FileName);
                CarregaPreview(dialogo.FileName);
                AtualizaNomeHabilitado();
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
                MostraErro("Não foi possível abrir a imagem: " + ex.Message);
            }
        }

        private void CarregaPreview(string caminho)
        {
            imgPreview.Source = null;

            try
            {
                if (!string.IsNullOrEmpty(caminho) && File.Exists(caminho))
                {
                    // OnLoad libera o arquivo logo após a leitura (permite sobrescrever o PNG depois).
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                    bi.UriSource = new Uri(caminho, UriKind.Absolute);
                    bi.EndInit();
                    bi.Freeze();
                    imgPreview.Source = bi;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
            }

            AtualizaPreviewVazio();
        }

        private static ImageSource BitmapParaImageSource(System.Drawing.Bitmap bitmap)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                ms.Position = 0;

                BitmapImage bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.StreamSource = ms;
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
        }

        // ---- Salvar o clique do editor
        private void SalvarEditor_Click(object sender, RoutedEventArgs e)
        {
            editorErro.Visibility = Visibility.Collapsed;

            bool imagem = rbTipoImg.IsChecked == true;

            int qtd, intervalo, pre, pos;
            bool ok = int.TryParse(txtQtd.Text, out qtd);
            ok &= int.TryParse(txtIntervalo.Text, out intervalo);
            ok &= int.TryParse(txtPre.Text, out pre);
            ok &= int.TryParse(txtPos.Text, out pos);

            if (!ok || qtd < 1 || intervalo < 0 || pre < 0 || pos < 0)
            {
                MostraErro("Preencha a quantidade (mínimo 1) e os tempos com números válidos.");
                return;
            }

            Clique novo = new Clique()
            {
                Tipo = imagem ? TipoCliqueEnum.Imagem : TipoCliqueEnum.Posicional,
                Imagem = imagem,
                qtdCliques = qtd,
                TempoIntervalo = intervalo,
                PreSleep = pre,
                PosSleep = pos
            };

            if (!imagem)
            {
                if (!_posDefinida)
                {
                    MostraErro("Selecione a posição do clique na tela.");
                    return;
                }

                novo.posX = _posX;
                novo.posY = _posY;
            }
            else
            {
                string fileName;
                if (!TentaSalvarImagem(out fileName))
                    return;

                novo.FileName = fileName;
            }

            if (_modo == ModoEditor.Editar && _editando != null)
            {
                novo.Id = _editando.Id;
                CliquesControlador.Edit(novo);
            }
            else if (rbInsAcima.IsChecked == true && _refInsercao != null)
            {
                CliquesControlador.AddUp(_refInsercao, novo);
            }
            else if (rbInsAbaixo.IsChecked == true && _refInsercao != null)
            {
                CliquesControlador.AddDown(_refInsercao, novo);
            }
            else
            {
                CliquesControlador.Add(novo);
            }

            FechaEditor();
            RecarregaFluxo();
        }

        // Devolve o FileName a guardar no clique. Salva o print novo em Prints\ quando houver.
        private bool TentaSalvarImagem(out string fileName)
        {
            fileName = null;

            if (_arquivoExistente != null)
            {
                fileName = _arquivoExistente;
                return true;
            }

            if (_printPendente == null)
            {
                MostraErro("Capture uma região da tela ou carregue uma imagem existente.");
                return false;
            }

            string nome = (txtNomeImagem.Text ?? string.Empty).Trim();
            if (nome.Length == 0)
            {
                MostraErro("Informe um nome para o arquivo da imagem.");
                return false;
            }
            if (nome.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                MostraErro("O nome da imagem contém caracteres inválidos.");
                return false;
            }

            Directory.CreateDirectory(Caminhos.PastaPrints);
            string destino = Path.Combine(Caminhos.PastaPrints, nome + ".png");

            bool mesmoArquivoDoClique = _editando != null &&
                string.Equals(Caminhos.ResolveImagem(_editando.FileName), destino, StringComparison.OrdinalIgnoreCase);

            if (File.Exists(destino) && !mesmoArquivoDoClique)
            {
                MessageBoxResult resposta = MessageBox.Show(this,
                    "Já existe uma imagem chamada \"" + nome + "\". Substituir?",
                    "Substituir imagem", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (resposta != MessageBoxResult.Yes)
                    return false;
            }

            string temp = Path.Combine(Caminhos.PastaPrints, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                // Grava num temporário e só então sobrescreve: se falhar, o original continua intacto.
                _printPendente.Save(temp, System.Drawing.Imaging.ImageFormat.Png);
                File.Copy(temp, destino, true);
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
                MostraErro("Não foi possível salvar " + nome + ".png: " + ex.Message);
                return false;
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }

            fileName = "Prints\\" + nome + ".png";
            _printPendente.Dispose();
            _printPendente = null;
            return true;
        }
        #endregion

        #region Saves (sobreposição)
        private void btnSavesClick(object sender, RoutedEventArgs e)
        {
            _saves = JsonUtil.CarregaJsons();
            AtualizaListaSaves();

            int total = CliquesControlador.Cliques.Count;
            savesResumoLbl.Text = "SALVAR O FLUXO ATUAL (" + total + (total == 1 ? " CLIQUE)" : " CLIQUES)");
            txtNovoSave.Text = string.Empty;

            SavesOverlay.Visibility = Visibility.Visible;
            txtNovoSave.Focus();
        }

        private void AtualizaListaSaves()
        {
            ListaSaves.ItemsSource = null;
            ListaSaves.ItemsSource = _saves;
            savesVazioLbl.Visibility = _saves.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void FecharSaves_Click(object sender, RoutedEventArgs e)
        {
            SavesOverlay.Visibility = Visibility.Collapsed;
        }

        private void SavesOverlay_MouseDown(object sender, MouseButtonEventArgs e)
        {
            // Clique fora do cartão (no fundo escurecido) fecha o painel.
            if (ReferenceEquals(e.OriginalSource, SavesOverlay))
                SavesOverlay.Visibility = Visibility.Collapsed;
        }

        private void SaveCarregar_Click(object sender, RoutedEventArgs e)
        {
            FrameworkElement elemento = sender as FrameworkElement;
            Save save = elemento == null ? null : elemento.DataContext as Save;
            if (save == null)
                return;

            CliquesControlador.Carregar(save.Sequencia);
            FechaEditor();
            RecarregaFluxo();
            SavesOverlay.Visibility = Visibility.Collapsed;

            imprimeConsole("Fluxo \"" + save.Nome + "\" carregado (" + CliquesControlador.Cliques.Count + " cliques).");
        }

        private void SaveExcluir_Click(object sender, RoutedEventArgs e)
        {
            FrameworkElement elemento = sender as FrameworkElement;
            Save save = elemento == null ? null : elemento.DataContext as Save;
            if (save == null)
                return;

            MessageBoxResult resposta = MessageBox.Show(this,
                "Excluir o fluxo \"" + save.Nome + "\"?",
                "Excluir fluxo", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (resposta != MessageBoxResult.Yes)
                return;

            _saves.Remove(save);
            if (!JsonUtil.ModifiarJson(_saves))
                MessageBox.Show(this, "Não foi possível excluir o save. Veja o log para detalhes.");

            AtualizaListaSaves();
        }

        private void SalvarFluxoAtual_Click(object sender, RoutedEventArgs e)
        {
            string nome = (txtNovoSave.Text ?? string.Empty).Trim();

            if (nome.Length == 0 || CliquesControlador.Cliques.Count == 0)
            {
                MessageBox.Show(this, "Informe um nome e tenha ao menos um clique no fluxo.");
                return;
            }

            Save existente = _saves.FirstOrDefault(s =>
                string.Equals(s.Nome, nome, StringComparison.OrdinalIgnoreCase));
            if (existente != null)
            {
                MessageBoxResult resposta = MessageBox.Show(this,
                    "Já existe um fluxo chamado \"" + nome + "\". Substituir?",
                    "Substituir fluxo", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (resposta != MessageBoxResult.Yes)
                    return;

                _saves.Remove(existente);
            }

            _saves.Add(new Save() { Nome = nome, Sequencia = CliquesControlador.Snapshot() });

            if (!JsonUtil.ModifiarJson(_saves))
            {
                MessageBox.Show(this, "Não foi possível salvar. Veja o log para detalhes.");
                return;
            }

            txtNovoSave.Text = string.Empty;
            AtualizaListaSaves();
            imprimeConsole("Fluxo \"" + nome + "\" salvo.");
        }
        #endregion

        #region Log
        private void LimparLog_Click(object sender, RoutedEventArgs e)
        {
            ConsolePanel.Children.Clear();
        }

        // Adiciona uma linha ao log (somente na thread da interface).
        // Mantém no máximo MaxLinhasConsole linhas para o painel não crescer sem limite.
        private void AdicionaLinhaConsole(string message)
        {
            ConsolePanel.Children.Add(new TextBlock()
            {
                Text = message,
                Foreground = CorDaLinha(message),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 1, 0, 1)
            });

            while (ConsolePanel.Children.Count > MaxLinhasConsole)
                ConsolePanel.Children.RemoveAt(0);

            ScrollConsole.ScrollToEnd();
        }

        private Brush CorDaLinha(string m)
        {
            if (m.StartsWith("Erro")) return _bPerigo;
            if (m.Contains("tentativa") || m.Contains("não encontrad") || m.Contains("correspondência") ||
                m.Contains("interrompida") || m.StartsWith("Fluxo vazio")) return _bAviso;
            if (m.StartsWith("Clique ") || m.StartsWith("Teste: clique")) return _bSucesso;
            if (m.StartsWith("Aguardando") || m.StartsWith("Pausa")) return _bMudo;
            if (m.StartsWith("Inicio") || m.StartsWith("Fim") || m.StartsWith("Execução") ||
                m.StartsWith("Ctrl") || m.StartsWith("Comando") || m.StartsWith("Fluxo \"")) return _bAcento;
            return _bTexto;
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
                if (tentativaAtual != 2 && ConsolePanel.Children.Count > 0)
                    ConsolePanel.Children.RemoveAt(ConsolePanel.Children.Count - 1);

                AdicionaLinhaConsole("Clique " + Tipo + " tentativa: " + tentativaAtual + "/" + TentativaMax);
            }));
        }
        #endregion

        #region Teclado / janela
        private void Cabecalho_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                // Duplo clique no cabeçalho maximiza/restaura, como numa barra de título normal.
                WindowState = WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;
            }
            else if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void Minimizar_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void Fechar_Click(object sender, RoutedEventArgs e)
        {
            Close();   // o handler de Closing já interrompe uma execução em andamento
        }

        // Com WindowStyle=None o Windows estende a janela maximizada para fora da tela
        // (a borda invisível de redimensionamento). A margem compensa isso.
        private void AjustaMargemMaximizada()
        {
            RaizJanela.Margin = WindowState == WindowState.Maximized
                ? SystemParameters.WindowResizeBorderThickness
                : new Thickness(0);
        }
        private void Janela_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape)
                return;

            if (SavesOverlay.Visibility == Visibility.Visible)
            {
                SavesOverlay.Visibility = Visibility.Collapsed;
                e.Handled = true;
            }
            else if (_modo != ModoEditor.Nenhum && AreaEdicao.IsEnabled)
            {
                FechaEditor();
                e.Handled = true;
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private void AplicaTituloEscuro()
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                int ligado = 1;
                // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE (19 nas primeiras versões do Windows 10)
                if (DwmSetWindowAttribute(handle, 20, ref ligado, sizeof(int)) != 0)
                    DwmSetWindowAttribute(handle, 19, ref ligado, sizeof(int));
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
            }
        }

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