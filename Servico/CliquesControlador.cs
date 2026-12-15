using AutomateClickerBrielina.Entidades;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AutomateClickerBrielina.Servico
{
    public class CliquesControlador
    {
        public List<Clique> Cliques;

        public CliquesControlador()
        {
            Cliques = new List<Clique>();
        }

        /// <summary>
        /// Cópia da lista para a execução trabalhar sem ser afetada por edições na interface.
        /// </summary>
        public List<Clique> Snapshot()
        {
            return Cliques.ToList();
        }

        /// <summary>
        /// Substitui o fluxo atual (ex.: ao carregar um Save). Saves antigos podem ter
        /// Ids repetidos (bug anterior em "Adicionar acima/abaixo"), então são corrigidos aqui.
        /// </summary>
        public void Carregar(List<Clique> cliques)
        {
            Cliques = cliques ?? new List<Clique>();

            if (Cliques.Select(c => c.Id).Distinct().Count() != Cliques.Count)
            {
                for (int i = 0; i < Cliques.Count; i++)
                    Cliques[i].Id = i;
            }
        }

        private int ProximoId()
        {
            return Cliques.Count == 0 ? 0 : Cliques.Max(c => c.Id) + 1;
        }

        public void Remove(Clique clique)
        {
            Cliques.Remove(clique);
        }

        internal void Add(Clique clique)
        {
            clique.Id = ProximoId();
            Cliques.Add(clique);
        }

        public void Edit(Clique clique)
        {
            var cliqueAtual = Cliques.FirstOrDefault(x => x.Id == clique.Id);
            if (cliqueAtual != null)
            {
                cliqueAtual.Tipo = clique.Tipo;
                cliqueAtual.posX = clique.posX;
                cliqueAtual.posY = clique.posY;
                cliqueAtual.PreSleep = clique.PreSleep;
                cliqueAtual.PosSleep = clique.PosSleep;
                cliqueAtual.qtdCliques = clique.qtdCliques;
                cliqueAtual.TempoIntervalo = clique.TempoIntervalo;
                cliqueAtual.FileName = clique.FileName;
                cliqueAtual.Imagem = clique.Imagem;
            }
        }

        public void AddUp(Clique refClique, Clique newClique)
        {
            newClique.Id = ProximoId();

            int indice = Cliques.IndexOf(refClique);
            if (indice < 0)
                Cliques.Add(newClique);
            else
                Cliques.Insert(indice, newClique);
        }

        public void AddDown(Clique refClique, Clique newClique)
        {
            newClique.Id = ProximoId();

            int indice = Cliques.IndexOf(refClique);
            if (indice < 0)
                Cliques.Add(newClique);
            else
                Cliques.Insert(indice + 1, newClique);
        }
    }
}
