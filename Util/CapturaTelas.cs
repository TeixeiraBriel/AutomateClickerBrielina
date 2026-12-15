using OpenCvSharp;
using Serilog;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;


namespace AutomateClickerBrielina.Util
{
    public static class CapturaTelas
    {
        private const double LimiarPadrao = 0.80;

        private class TemplateEmCache
        {
            public DateTime UltimaGravacaoUtc;
            public Mat Gray;
        }

        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, TemplateEmCache> Cache =
            new Dictionary<string, TemplateEmCache>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Quando true, salva a captura de tela usada na busca em "debug\ScreenSearchIn.png".
        /// Desligado por padrão: codificar um PNG de tela cheia a cada tentativa era o
        /// maior custo da busca por imagem.
        /// </summary>
        public static bool SalvarDebug { get; set; } = false;

        /// <summary>
        /// false (padrão): procura só no monitor principal, como na versão original.
        /// true: procura em todos os monitores (mais lento em configurações grandes).
        /// </summary>
        public static bool TodosOsMonitores { get; set; } = false;

        /// <summary>
        /// Melhor pontuação (0 a 1) da última busca. Serve para diagnosticar buscas que falham:
        /// valores próximos de 0,80 indicam que a imagem existe mas está um pouco diferente.
        /// </summary>
        public static double UltimoScore { get; private set; }

        public static Bitmap CapturaSelecao(int left, int top, int width, int height)
        {
            left -= 6; top -= 6; width += 1; height += 1;
            if (width < 0)
            {
                left += width;
                width *= -1;
            }
            if (height < 0)
            {
                top += height;
                height *= -1;
            }

            Bitmap screenCapture = new Bitmap(width, height);

            using (Graphics g = Graphics.FromImage(screenCapture))
            {
                g.CopyFromScreen(left,
                                 top,
                                 0, 0,
                                 new System.Drawing.Size(width, height),
                                 CopyPixelOperation.SourceCopy);
            }

            return screenCapture;
        }

        public static Bitmap CapturaSelecaoFromImage(Bitmap image, int left, int top, int width, int height)
        {
            left -= 6; top -= 6; width += 1; height += 1;
            if (width < 0)
            {
                left += width;
                width *= -1;
            }
            if (height < 0)
            {
                top += height;
                height *= -1;
            }

            Bitmap croppedBitmap = new Bitmap(width, height);

            Rectangle cropRectangle = new Rectangle(left, top, width, height);

            using (Graphics g = Graphics.FromImage(croppedBitmap))
            {
                g.DrawImage(image, new Rectangle(0, 0, croppedBitmap.Width, croppedBitmap.Height),
                            cropRectangle,
                            GraphicsUnit.Pixel);
            }

            return croppedBitmap;
        }

        /// <summary>
        /// Lista os prints salvos (do mais antigo para o mais recente), ignorando
        /// os arquivos de debug.
        /// </summary>
        public static List<string> ListaNomesPrints()
        {
            string pasta = Caminhos.PastaPrints;
            if (!Directory.Exists(pasta))
                return new List<string>();

            return Directory.GetFiles(pasta, "*.png")
                .Where(f => !Path.GetFileName(f).StartsWith("ScreenSearch", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => File.GetLastWriteTime(f))
                .ToList();
        }

        /// <summary>
        /// Procura a imagem na tela (monitor principal, todos os monitores ou só na região informada).
        /// Devolve o centro da imagem encontrada em coordenadas de tela.
        /// </summary>
        public static (bool Existe, int X, int Y) ValidaImagem(
            string nomeImagem, System.Drawing.Rectangle? regiao = null, double threshold = LimiarPadrao)
        {
            UltimoScore = 0;

            try
            {
                string caminho = Caminhos.ResolveImagem(nomeImagem);
                if (string.IsNullOrEmpty(caminho) || !File.Exists(caminho))
                {
                    Log.Warning("Imagem não encontrada em disco: {Caminho}", caminho);
                    return (false, 0, 0);
                }

                Mat template = ObterTemplate(caminho);
                if (template == null || template.Empty())
                {
                    Log.Warning("Não foi possível decodificar a imagem: {Caminho}", caminho);
                    return (false, 0, 0);
                }

                System.Drawing.Rectangle area = regiao
                    ?? (TodosOsMonitores ? SystemInformation.VirtualScreen : Screen.PrimaryScreen.Bounds);

                // Mesmo formato de captura da versão original (o Clone para 24bpp é feito em Localiza).
                using (var screen = new Bitmap(area.Width, area.Height))
                {
                    using (Graphics g = Graphics.FromImage(screen))
                    {
                        g.CopyFromScreen(area.X, area.Y, 0, 0, area.Size, CopyPixelOperation.SourceCopy);
                    }

                    if (SalvarDebug)
                        SalvaDebug(screen);

                    int x, y;
                    double score;
                    bool achou = Localiza(template, screen, threshold, out x, out y, out score);
                    UltimoScore = score;

                    if (!achou)
                    {
                        Log.Information(
                            "Busca de {Imagem}: melhor correspondência {Score:F3} (mínimo {Limiar:F2}); template {W}x{H}, área {AW}x{AH}",
                            Path.GetFileName(caminho), score, threshold,
                            template.Width, template.Height, area.Width, area.Height);
                        return (false, 0, 0);
                    }

                    return (
                        true,
                        area.X + x + (template.Width / 2),
                        area.Y + y + (template.Height / 2)
                    );
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
                return (false, 0, 0);
            }
        }

        private static bool Localiza(Mat templateGray, Bitmap source, double threshold,
            out int x, out int y, out double score)
        {
            x = 0;
            y = 0;
            score = 0;

            // Mesmo processamento da versão original: Clone para 24bpp, depois escala de cinza.
            using (var srcNorm = source.Clone(
                new System.Drawing.Rectangle(0, 0, source.Width, source.Height),
                System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            using (var sourceMat = OpenCvSharp.Extensions.BitmapConverter.ToMat(srcNorm))
            using (var sourceGray = new Mat())
            using (var result = new Mat())
            {
                Cv2.CvtColor(sourceMat, sourceGray, ColorConversionCodes.BGR2GRAY);

                if (templateGray.Width > sourceGray.Width ||
                    templateGray.Height > sourceGray.Height)
                {
                    return false;
                }

                Cv2.MatchTemplate(sourceGray, templateGray, result, TemplateMatchModes.CCoeffNormed);
                Cv2.MinMaxLoc(result, out _, out double maxVal, out _, out OpenCvSharp.Point maxLoc);

                score = maxVal;
                if (maxVal >= threshold)
                {
                    x = maxLoc.X;
                    y = maxLoc.Y;
                    return true;
                }

                return false;
            }
        }

        /// <summary>
        /// Carrega a imagem uma vez (em escala de cinza) e reaproveita nas próximas
        /// tentativas. Recarrega se o arquivo foi sobrescrito.
        /// </summary>
        private static Mat ObterTemplate(string caminho)
        {
            DateTime gravacao = File.GetLastWriteTimeUtc(caminho);

            lock (CacheLock)
            {
                TemplateEmCache item;
                if (Cache.TryGetValue(caminho, out item) && item.UltimaGravacaoUtc == gravacao)
                    return item.Gray;

                // O Mat antigo não é descartado aqui: pode estar em uso por outra thread.
                Mat gray = CarregaTemplateCinza(caminho);
                Cache[caminho] = new TemplateEmCache { UltimaGravacaoUtc = gravacao, Gray = gray };
                return gray;
            }
        }

        // Mesmo caminho da versão original: Bitmap -> 24bpp -> Mat -> cinza.
        private static Mat CarregaTemplateCinza(string caminho)
        {
            using (var bmp = new Bitmap(caminho))
            using (var bmp24 = bmp.Clone(
                new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height),
                System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            using (var mat = OpenCvSharp.Extensions.BitmapConverter.ToMat(bmp24))
            {
                var gray = new Mat();
                Cv2.CvtColor(mat, gray, ColorConversionCodes.BGR2GRAY);
                return gray;
            }
        }

        private static void SalvaDebug(Bitmap screen)
        {
            try
            {
                string pasta = Path.Combine(Caminhos.Base, "debug");
                Directory.CreateDirectory(pasta);
                screen.Save(Path.Combine(pasta, "ScreenSearchIn.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
            }
        }
    }
}
