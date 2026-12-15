using AutomateClickerBrielina.Entidades;
using AutomateClickerBrielina.Enums;
using AutomateClickerBrielina.Servico;
using AutomateClickerBrielina.Util;
using System;
using System.CodeDom;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
namespace AutomateClickerBrielina.Controls
{
    /// <summary>
    /// Lógica interna para SalvarPrint.xaml
    /// </summary>
    public partial class SalvarPrint : Page
    {
        private Bitmap Print;
        private string _FileName;
        private CliquesControlador CliquesControlador;
        FuncaoCrudCliqueEnum _funcaoCrudCliqueEnum;
        Clique _clique;
        // true quando o usuário escolheu um PNG já existente (botão Carregar): nesse caso
        // o arquivo é usado como está, sem apagar nem regravar.
        private bool _usandoArquivoExistente = false;
        public SalvarPrint(FuncaoCrudCliqueEnum funcaoCrudCliqueEnum, Bitmap _print, Clique clique = null)
        {
            InitializeComponent();
            _funcaoCrudCliqueEnum = funcaoCrudCliqueEnum;
            _clique = clique;
            Print = _print;
            CliquesControlador = MainWindow.CliquesControlador;
            InicializaImagem();
            inputName.IsReadOnly = false;
        }
        void InicializaImagem()
        {
            try
            {
                if (_funcaoCrudCliqueEnum == FuncaoCrudCliqueEnum.Adicionar)
                {
                    btnConcluir.Click += (s, e) => AdicionarClique(s, e);
                }
                else if (_funcaoCrudCliqueEnum == FuncaoCrudCliqueEnum.Editar)
                {
                    btnConcluir.Click += (s, e) => EditarClique(s, e);
                    btnConcluir.Content = "Editar";
                    string caminhoDoArquivo = Caminhos.ResolveImagem(_clique.FileName);
                    imagePanel.Source = buscarImage(caminhoDoArquivo);
                    inputName.Text = Path.GetFileNameWithoutExtension(_clique.FileName);
                    inputName.IsReadOnly = true;
                    _FileName = caminhoDoArquivo;
                }
                if (Print == null)
                    return;
                BitmapSource bitmapSource = GeraBitmapSource();
                imagePanel.Source = bitmapSource;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao carregar a imagem: {ex.Message}");
            }
        }
        BitmapSource GeraBitmapSource()
        {
            IntPtr hBitmap = Print.GetHbitmap();
            BitmapSource bitmapSource = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            // Libera o recurso do HBitmap para evitar vazamento de memória
            DeleteObject(hBitmap);
            return bitmapSource;
        }
        private bool SalvarArquivoImagem()
        {
            if (Print == null)
                return false;

            string nome = (inputName.Text ?? string.Empty).Trim();
            if (nome.Length == 0)
            {
                MessageBox.Show("Favor inserir nome do arquivo.");
                return false;
            }
            if (nome.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                MessageBox.Show("O nome do arquivo contém caracteres inválidos.");
                return false;
            }

            Directory.CreateDirectory(Caminhos.PastaPrints);
            string destino = Path.Combine(Caminhos.PastaPrints, nome + ".png");
            string temp = Path.Combine(Caminhos.PastaPrints, Guid.NewGuid().ToString("N") + ".tmp");

            try
            {
                // Grava primeiro em arquivo temporário e só então sobrescreve o destino.
                // Antes o PNG antigo era apagado antes de salvar o novo: se o salvamento
                // falhasse, a imagem original se perdia.
                Print.Save(temp, ImageFormat.Png);
                File.Copy(temp, destino, true);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Não foi possível salvar {nome}.png (arquivo em uso?): {ex.Message}");
                return false;
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }

            _FileName = $"Prints\\{nome}.png";
            return true;
        }

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);
        private void Carregar(object sender, RoutedEventArgs e)
        {
            System.Windows.Forms.OpenFileDialog openFileDialog = new System.Windows.Forms.OpenFileDialog();
            // Defina as propriedades do OpenFileDialog conforme necessário
            openFileDialog.Title = "Selecionar Arquivo";
            openFileDialog.Filter = "Arquivos PNG|*.png|Todos os Arquivos|*.*";
            openFileDialog.DefaultExt = "png";
            // Defina o diretório inicial relativo à aplicação
            Directory.CreateDirectory(Caminhos.PastaPrints);
            openFileDialog.InitialDirectory = Caminhos.PastaPrints;
            // Abra o diálogo e verifique se o usuário selecionou um arquivo
            if (openFileDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                string caminhoDoArquivo = openFileDialog.FileName;
                imagePanel.Source = buscarImage(caminhoDoArquivo);
                inputName.Text = Path.GetFileNameWithoutExtension(caminhoDoArquivo);
                inputName.IsReadOnly = true;
                // Dentro da pasta do app guarda caminho relativo; fora dela, absoluto.
                _FileName = Caminhos.ParaRelativo(caminhoDoArquivo);
                _usandoArquivoExistente = true;
            }
        }
        private BitmapImage buscarImage(string caminho)
        {
            // OnLoad carrega a imagem na memória e libera o arquivo. Sem isso o WPF mantinha
            // o PNG travado (origem do aviso "arquivo em uso" ao regravar o print).
            BitmapImage bitmapImage = new BitmapImage();
            bitmapImage.BeginInit();
            bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
            bitmapImage.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bitmapImage.UriSource = new Uri(caminho, UriKind.RelativeOrAbsolute);
            bitmapImage.EndInit();
            return bitmapImage;
        }

        private void AdicionarClique(object sender, RoutedEventArgs e)
        {
            if (Print == null && !_usandoArquivoExistente)
            {
                MessageBox.Show("Capture um novo print ou carregue uma imagem existente.");
                return;
            }

            if (!_usandoArquivoExistente && !SalvarArquivoImagem())
                return;

            CliquesControlador.Add(new Clique()
            {
                Tipo = TipoCliqueEnum.Imagem,
                FileName = _FileName,
                Imagem = true,
                PosSleep = 0,
                PreSleep = 0,
                qtdCliques = 1,
                TempoIntervalo = 0,
                posX = 0,
                posY = 0
            });

            if (Print != null)
                Print.Dispose();
            Window.GetWindow(this).Close();
        }
        private void EditarClique(object sender, RoutedEventArgs e)
        {
            // Sem print novo e sem arquivo escolhido não há o que alterar.
            // Antes, esse caso apagava o PNG do clique e não salvava nada.
            if (Print == null && !_usandoArquivoExistente)
            {
                Window.GetWindow(this).Close();
                return;
            }

            if (!_usandoArquivoExistente && !SalvarArquivoImagem())
                return;

            _clique.FileName = _FileName;
            CliquesControlador.Edit(_clique);
            if (Print != null)
                Print.Dispose();
            Window.GetWindow(this).Close();
        }

        private void FecharJanela(object sender, RoutedEventArgs e)
        {
            if (Print != null)
                Print.Dispose();
            Window.GetWindow(this).Close();
        }
        private void NovoPrint(object sender, RoutedEventArgs e)
        {
            if (Print != null)
                Print.Dispose();
            (Window.GetWindow(this) as CliquesAdionador).previnirAbrirGerenciadorFluxo = true;  
            Window.GetWindow(this).Close();
            switch (_funcaoCrudCliqueEnum)
            {
                case FuncaoCrudCliqueEnum.Adicionar:
                    new Transparente(_funcaoCrudCliqueEnum, TipoCliqueEnum.Imagem).Show();
                    break;
                case FuncaoCrudCliqueEnum.Editar:
                    new Transparente(_funcaoCrudCliqueEnum, TipoCliqueEnum.Imagem, null, _clique).Show();
                    break;
                default:
                    break;
            }
        }
    }
}