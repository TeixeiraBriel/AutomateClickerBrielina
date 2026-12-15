using AutomateClickerBrielina.Enums;
using AutomateClickerBrielina.Util;
using Serilog;
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AutomateClickerBrielina.Controls
{
    /// <summary>
    /// Sobreposição de tela cheia usada para (1) marcar a posição de um clique ou
    /// (2) recortar a região de uma imagem. Não navega mais para outras janelas:
    /// devolve o resultado por callback e a janela principal continua a mesma.
    /// Esc ou botão direito cancelam.
    /// </summary>
    public partial class Transparente : Window
    {
        private readonly Action<int, int> _aoSelecionarPosicao;
        private readonly Action<System.Drawing.Bitmap> _aoCapturar;
        private readonly Action _aoCancelar;

        private bool _arrastando;
        private System.Windows.Point _inicio;
        private System.Drawing.Bitmap _printTela;
        private bool _finalizado;
        private bool _falhaInicial;

        /// <summary>Abre a sobreposição para escolher um ponto da tela.</summary>
        public static void SelecionarPosicao(Action<int, int> aoSelecionar, Action aoCancelar)
        {
            new Transparente(TipoCliqueEnum.Posicional, aoSelecionar, null, aoCancelar).Show();
        }

        /// <summary>Abre a sobreposição para arrastar e recortar uma região da tela.</summary>
        public static void CapturarRegiao(Action<System.Drawing.Bitmap> aoCapturar, Action aoCancelar)
        {
            new Transparente(TipoCliqueEnum.Imagem, null, aoCapturar, aoCancelar).Show();
        }

        private Transparente(
            TipoCliqueEnum tipo,
            Action<int, int> aoSelecionarPosicao,
            Action<System.Drawing.Bitmap> aoCapturar,
            Action aoCancelar)
        {
            InitializeComponent();

            _aoSelecionarPosicao = aoSelecionarPosicao;
            _aoCapturar = aoCapturar;
            _aoCancelar = aoCancelar;

            WindowState = WindowState.Maximized;
            WindowStyle = WindowStyle.None;
            Topmost = true;
            Cursor = Cursors.Cross;

            KeyDown += OnKeyDown;
            MouseRightButtonDown += (s, e) => Cancelar();
            Closed += OnClosed;
            Loaded += (s, e) =>
            {
                Activate();
                Focus();
                if (_falhaInicial)
                    Cancelar();
            };

            if (tipo == TipoCliqueEnum.Posicional)
            {
                // Praticamente invisível (alpha 5/255), mas ainda recebe o clique:
                // pixels com alpha 0 deixariam o clique passar para a janela de baixo.
                backgroundPanel.Background = new SolidColorBrush(Color.FromArgb(0x05, 0, 0, 0));
                imagePanel.Source = null;
                dicaLbl.Text = "Clique no ponto desejado   •   Esc cancela";
                MouseLeftButtonDown += OnPosicaoClick;
            }
            else
            {
                dicaLbl.Text = "Arraste para selecionar a área da imagem   •   Esc cancela";
                MouseLeftButtonDown += OnInicioArrasto;
                MouseMove += OnArrasto;
                MouseLeftButtonUp += OnFimArrasto;

                try
                {
                    InicializaPrint();
                }
                catch (Exception ex)
                {
                    Log.Error(ex, ex.Message);
                    _falhaInicial = true;
                }
            }
        }

        private void InicializaPrint()
        {
            var tela = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            _printTela = CapturaTelas.CapturaSelecao(6, 6, tela.Width, tela.Height);
            imagePanel.Source = ConverteBitmap(_printTela);
            imagePanel.Opacity = 0.8;
            backgroundPanel.Background = new SolidColorBrush(Colors.Black);
        }

        #region Posicional
        private void OnPosicaoClick(object sender, MouseButtonEventArgs e)
        {
            var pos = AutoIt.AutoItX.MouseGetPos();
            int x = pos.X;
            int y = pos.Y;

            Finaliza(() => _aoSelecionarPosicao(x, y));
        }
        #endregion

        #region Recorte de imagem
        private void OnInicioArrasto(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 1)
                return;

            _arrastando = true;
            _inicio = e.GetPosition(this);
            CaptureMouse();

            Canvas.SetLeft(selecao, _inicio.X);
            Canvas.SetTop(selecao, _inicio.Y);
            selecao.Width = 0;
            selecao.Height = 0;
            selecao.Visibility = Visibility.Visible;
        }

        private void OnArrasto(object sender, MouseEventArgs e)
        {
            if (!_arrastando)
                return;

            System.Windows.Point atual = e.GetPosition(this);
            Canvas.SetLeft(selecao, Math.Min(_inicio.X, atual.X));
            Canvas.SetTop(selecao, Math.Min(_inicio.Y, atual.Y));
            selecao.Width = Math.Abs(atual.X - _inicio.X);
            selecao.Height = Math.Abs(atual.Y - _inicio.Y);
        }

        private void OnFimArrasto(object sender, MouseButtonEventArgs e)
        {
            if (!_arrastando)
                return;

            _arrastando = false;
            ReleaseMouseCapture();

            // As posições do mouse no WPF são double (fracionárias com escala de tela
            // diferente de 100%), então arredondamos explicitamente.
            int left = (int)Math.Round(_inicio.X) - 2;
            int top = (int)Math.Round(_inicio.Y) + 2;
            System.Windows.Point final = e.GetPosition(this);
            int width = (int)Math.Round(final.X - _inicio.X);
            int height = (int)Math.Round(final.Y - _inicio.Y);

            // Clique sem arrastar (ou área minúscula): ignora e deixa tentar de novo.
            if (Math.Abs(width) < 4 || Math.Abs(height) < 4)
            {
                selecao.Visibility = Visibility.Collapsed;
                return;
            }

            System.Drawing.Bitmap recorte;
            try
            {
                recorte = CapturaTelas.CapturaSelecaoFromImage(_printTela, left, top, width, height);
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
                Cancelar();
                return;
            }

            Finaliza(() => _aoCapturar(recorte));
        }
        #endregion

        #region Encerramento
        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
                Cancelar();
        }

        private void Cancelar()
        {
            Finaliza(_aoCancelar);
        }

        // Fecha a sobreposição e só então entrega o resultado (a tela já está livre).
        private void Finaliza(Action acao)
        {
            if (_finalizado)
                return;

            _finalizado = true;
            Close();
            LiberaPrintTela();

            try
            {
                if (acao != null)
                    acao();
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
            }
        }

        // Janela fechada por outro meio (ex.: Alt+F4): trata como cancelamento.
        private void OnClosed(object sender, EventArgs e)
        {
            if (_finalizado)
                return;

            _finalizado = true;
            LiberaPrintTela();
            if (_aoCancelar != null)
                _aoCancelar();
        }

        private void LiberaPrintTela()
        {
            if (_printTela != null)
            {
                _printTela.Dispose();
                _printTela = null;
            }
        }
        #endregion

        private static BitmapImage ConverteBitmap(System.Drawing.Bitmap bitmap)
        {
            using (MemoryStream memoryStream = new MemoryStream())
            {
                bitmap.Save(memoryStream, System.Drawing.Imaging.ImageFormat.Bmp);
                memoryStream.Position = 0;

                BitmapImage bitmapImage = new BitmapImage();
                bitmapImage.BeginInit();
                bitmapImage.StreamSource = memoryStream;
                bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                bitmapImage.EndInit();
                bitmapImage.Freeze();

                return bitmapImage;
            }
        }
    }
}