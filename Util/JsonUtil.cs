using AutomateClickerBrielina.Entidades;
using Newtonsoft.Json;
using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AutomateClickerBrielina.Util
{
    /// <summary>
    /// Caminhos do aplicativo, sempre relativos à pasta do executável
    /// (e não ao diretório de trabalho, que muda ao abrir por atalho).
    /// </summary>
    public static class Caminhos
    {
        public static string Base
        {
            get { return AppDomain.CurrentDomain.BaseDirectory; }
        }

        public static string PastaPrints
        {
            get { return Path.Combine(Base, "Prints"); }
        }

        public static string PastaLogs
        {
            get { return Path.Combine(Base, "logs"); }
        }

        public static string ArquivoSaves
        {
            get { return Path.Combine(Base, "Saves.json"); }
        }

        /// <summary>
        /// O FileName do clique é guardado relativo ("Prints\\x.png") ou absoluto
        /// (imagem escolhida fora da pasta do app). Devolve sempre o caminho absoluto.
        /// </summary>
        public static string ResolveImagem(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return fileName;

            if (Path.IsPathRooted(fileName))
                return fileName;

            // Tenta primeiro a pasta do executável e, se o arquivo não estiver lá,
            // o diretório de trabalho (que era a base usada antes desta versão).
            string naBase = Path.Combine(Base, fileName);
            if (File.Exists(naBase))
                return naBase;

            string noDiretorioAtual = Path.Combine(Directory.GetCurrentDirectory(), fileName);
            if (File.Exists(noDiretorioAtual))
                return noDiretorioAtual;

            return naBase;
        }

        /// <summary>
        /// Converte para relativo quando o arquivo está dentro da pasta do app.
        /// </summary>
        public static string ParaRelativo(string caminho)
        {
            if (string.IsNullOrWhiteSpace(caminho))
                return caminho;

            string completo = Path.GetFullPath(caminho);
            string baseDir = Path.GetFullPath(Base);
            if (!baseDir.EndsWith(Path.DirectorySeparatorChar.ToString()))
                baseDir += Path.DirectorySeparatorChar;

            if (completo.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
                return completo.Substring(baseDir.Length);

            return completo;
        }
    }

    public class JsonUtil
    {
        public static List<Save> CarregaJsons()
        {
            string file = Caminhos.ArquivoSaves;

            try
            {
                if (!File.Exists(file))
                    return new List<Save>();

                string texto = File.ReadAllText(file, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(texto))
                    return new List<Save>();

                return JsonConvert.DeserializeObject<List<Save>>(texto) ?? new List<Save>();
            }
            catch (JsonException ex)
            {
                // Arquivo corrompido: guarda uma cópia para não perder os dados
                // quando o próximo salvamento sobrescrever o Saves.json.
                Log.Error(ex, "Saves.json inválido. Mantendo cópia de segurança.");
                try
                {
                    File.Copy(file, file + ".corrompido-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true);
                }
                catch (Exception exCopia)
                {
                    Log.Error(exCopia, exCopia.Message);
                }
                return new List<Save>();
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
                return new List<Save>();
            }
        }

        public static bool ModifiarJson(List<Save> newJson)
        {
            try
            {
                string output = JsonConvert.SerializeObject(newJson, Formatting.Indented);

                string destino = Caminhos.ArquivoSaves;
                string temp = destino + ".tmp";

                // Grava em arquivo temporário e troca: se o app cair no meio,
                // o Saves.json anterior continua íntegro.
                File.WriteAllText(temp, output, new UTF8Encoding(false));
                if (File.Exists(destino))
                    File.Replace(temp, destino, null);
                else
                    File.Move(temp, destino);

                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, ex.Message);
                return false;
            }
        }
    }
}
