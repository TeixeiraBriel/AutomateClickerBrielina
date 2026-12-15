using AutoIt;
using AutomateClickerBrielina.Entidades;
using AutomateClickerBrielina.Enums;
using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AutomateClickerBrielina.Util;
using System.Linq;

namespace AutomateClickerBrielina.Servico
{
    public class ExecucaoCliques
    {
        private const int TempoSegurancaLoopSegundos = 5;
        private const int TentativasMax = 10;

        // Cada tentativa de achar a imagem agora é rápida (não grava mais PNG em disco),
        // então este intervalo mantém a janela de espera total próxima da que existia antes.
        private const int IntervaloEntreTentativasMs = 500;

        private CancellationTokenSource cts;
        private Task tarefa;

        public MainWindow MainWindow;

        /// <summary>
        /// Quando true, a execução para ao não encontrar uma imagem (depois das tentativas).
        /// Padrão false: mantém o comportamento anterior (registra e segue para o próximo clique).
        /// </summary>
        public bool InterromperQuandoNaoEncontrar { get; set; } = false;

        public bool EmExecucao
        {
            get { return tarefa != null && !tarefa.IsCompleted; }
        }

        public void Inicia(bool loop, CliquesControlador cliquesControlador)
        {
            if (EmExecucao)
                return;

            // Cópia da lista: editar o fluxo na interface durante a execução
            // não derruba mais a thread (antes: "Collection was modified").
            List<Clique> cliques = cliquesControlador.Snapshot();

            cts = new CancellationTokenSource();
            CancellationToken token = cts.Token;
            tarefa = Task.Run(() => ExecutaAsync(loop, cliques, token));
        }

        public void Finaliza()
        {
            CancellationTokenSource atual = cts;
            if (atual != null)
                atual.Cancel();
        }

        private async Task ExecutaAsync(bool loop, List<Clique> cliques, CancellationToken ct)
        {
            MainWindow.imprimeConsole("Inicio Execução.");
            MainWindow.statusBtnsCliques(true);

            try
            {
                do
                {
                    if (loop)
                    {
                        MainWindow.imprimeConsole($"Pausa de segurança {TempoSegurancaLoopSegundos}s");
                        await EsperarAsync(TempoSegurancaLoopSegundos, ct);
                    }

                    foreach (Clique clique in cliques)
                    {
                        ct.ThrowIfCancellationRequested();

                        bool continuar = await RealizaCliqueAsync(clique, ct);
                        if (!continuar)
                        {
                            MainWindow.imprimeConsole("Execução interrompida: imagem não encontrada.");
                            return;
                        }
                    }
                } while (loop);
            }
            catch (OperationCanceledException)
            {
                MainWindow.imprimeConsole("Execução cancelada.");
            }
            catch (Exception ex)
            {
                // Antes, uma exceção aqui (dentro da thread) derrubava o aplicativo inteiro.
                Log.Error(ex, ex.Message);
                MainWindow.imprimeConsole($"Erro: {ex.Message}");
            }
            finally
            {
                MainWindow.marcaCliqueAtual(-1);
                MainWindow.statusBtnsCliques(false);
                MainWindow.imprimeConsole("Fim Execução.");
            }
        }

        /// <summary>
        /// Executa um clique do fluxo. Devolve false somente quando a execução deve parar.
        /// </summary>
        private async Task<bool> RealizaCliqueAsync(Clique clique, CancellationToken ct)
        {
            MainWindow.marcaCliqueAtual(clique.Id);

            if (clique.PreSleep > 0)
            {
                MainWindow.imprimeConsole($"Aguardando {clique.PreSleep}s");
                await EsperarAsync(clique.PreSleep, ct);
            }

            for (int i = 0; i < clique.qtdCliques; i++)
            {
                ct.ThrowIfCancellationRequested();

                // Coordenadas locais: a entidade do fluxo não é mais alterada pela execução
                // (antes, posX/posY eram sobrescritos e iam parar no Saves.json).
                int x = clique.posX;
                int y = clique.posY;
                bool encontrado = true;

                if (clique.Tipo == TipoCliqueEnum.Imagem)
                {
                    var achado = await ProcuraImagemAsync(clique, ct);
                    encontrado = achado.Existe;
                    x = achado.X;
                    y = achado.Y;
                }

                if (encontrado)
                {
                    ExecutarClique(x, y);
                    MainWindow.imprimeConsole($"Clique {clique.Tipo} {NomeCurto(clique.FileName)} X:{x} Y:{y}");
                }
                else
                {
                    MainWindow.imprimeConsole($"    \"{clique.FileName.Split('\\').LastOrDefault()}\" não encontrado.");
                    //MainWindow.imprimeConsole($"    melhor correspondência: {CapturaTelas.UltimoScore:F2} (mínimo 0,80)");

                    if (InterromperQuandoNaoEncontrar)
                        return false;
                }

                if (clique.TempoIntervalo > 0)
                {
                    MainWindow.imprimeConsole($"Aguardando {clique.TempoIntervalo}s");
                    await EsperarAsync(clique.TempoIntervalo, ct);
                }
            }

            if (clique.PosSleep > 0)
            {
                MainWindow.imprimeConsole($"Aguardando {clique.PosSleep}s");
                await EsperarAsync(clique.PosSleep, ct);
            }

            return true;
        }

        private async Task<(bool Existe, int X, int Y)> ProcuraImagemAsync(Clique clique, CancellationToken ct)
        {
            var resultado = CapturaTelas.ValidaImagem(clique.FileName);

            int tentativa = 2;
            while (!resultado.Existe && tentativa <= TentativasMax)
            {
                ct.ThrowIfCancellationRequested();

                MainWindow.imprimeContadorConsole(clique.Tipo.ToString(), tentativa, TentativasMax);
                await Task.Delay(IntervaloEntreTentativasMs, ct);

                resultado = CapturaTelas.ValidaImagem(clique.FileName);
                tentativa++;
            }

            return resultado;
        }

        private static void ExecutarClique(int x, int y)
        {
            // speed = 0: move o cursor instantaneamente. O padrão do AutoIt (10)
            // faz o cursor "deslizar" até o ponto, o que atrasa cada clique.
            AutoItX.MouseClick("LEFT", x, y, 1, 0);
        }

        private static string NomeCurto(string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
                return string.Empty;

            string nome = Path.GetFileNameWithoutExtension(fileName);
            return nome.Length > 5 ? nome.Substring(0, 5) + "..." : nome;
        }

        private static Task EsperarAsync(int segundos, CancellationToken ct)
        {
            return Task.Delay(TimeSpan.FromSeconds(segundos), ct);
        }
    }
}
