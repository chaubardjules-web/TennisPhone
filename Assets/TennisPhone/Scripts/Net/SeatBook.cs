using System;

namespace TennisPhone
{
    /// <summary>
    /// Qui occupe quelle place de joueur. Aucune connexion ici : seulement la règle, pour qu'elle
    /// se teste seule.
    ///
    /// Un téléphone qui revient retrouve sa place, reconnu par son identifiant ou, s'il en a changé
    /// (navigation privée, second onglet), par son adresse sur le réseau. Une place vide reste
    /// réservée un court moment, puis elle se libère : le joueur suivant la prend, et les places se
    /// resserrent vers la place 1. Sans cela, un joueur parti laissait une place fantôme, et le
    /// suivant se retrouvait « joueur 2 » d'une partie à un joueur, son téléphone sans effet.
    /// </summary>
    /// <typeparam name="T">Ce qui représente un téléphone connecté.</typeparam>
    public sealed class SeatBook<T> where T : class
    {
        /// <summary>Durée habituelle pendant laquelle une place vide reste réservée à celui qui l'occupait, en millisecondes.</summary>
        public const double DefaultReserveMs = 15000.0;

        /// <summary>
        /// Durée de réservation en cours, en millisecondes. Le jeu la raccourcit à l'accueil (les
        /// places s'y resserrent vite) et la rallonge pendant un match (une coupure de Wi-Fi ne
        /// doit pas coûter sa place à un joueur).
        /// </summary>
        public double ReserveMs = DefaultReserveMs;

        readonly T[] holders;
        readonly string[] ids;
        readonly string[] addresses;
        readonly double[] emptySince;

        public SeatBook(int count)
        {
            holders = new T[count];
            ids = new string[count];
            addresses = new string[count];
            emptySince = new double[count];
        }

        public int Count => holders.Length;

        /// <summary>Le téléphone qui occupe cette place, ou null.</summary>
        public T Holder(int slot)
        {
            return slot >= 0 && slot < holders.Length ? holders[slot] : null;
        }

        /// <summary>Place de ce téléphone, ou -1.</summary>
        public int SlotOf(T client)
        {
            for (int i = 0; i < holders.Length; i++)
            {
                if (holders[i] == client)
                {
                    return i;
                }
            }

            return -1;
        }

        // Une place vide que personne n'attend plus : jamais occupée, ou vide depuis assez longtemps.
        bool Free(int slot, double now)
        {
            return holders[slot] == null && (ids[slot] == null || now - emptySince[slot] > ReserveMs);
        }

        /// <summary>
        /// Donne une place à ce téléphone. Dans l'ordre : celle de son identifiant ; celle de son
        /// adresse, si elle est vide ou tenue par une page qui ne dit plus rien (l'ancien onglet du
        /// même téléphone) ; la première place libre ; la première place vide. Renvoie -1 si tout est pris.
        /// </summary>
        /// <param name="address">Adresse du téléphone sur le réseau ; null pour ne pas s'en servir.</param>
        /// <param name="isSilent">Dit si un téléphone connecté ne dit plus rien depuis un moment.</param>
        /// <param name="replaced">Le téléphone qui perd cette place au profit de celui-ci, ou null.</param>
        public int Assign(T client, string id, string address, double now, Func<T, bool> isSilent, out T replaced)
        {
            replaced = null;
            int slot = SlotOf(client);
            if (slot >= 0)
            {
                if (!string.IsNullOrEmpty(id))
                {
                    ids[slot] = id;
                }

                return slot;
            }

            if (!string.IsNullOrEmpty(id))
            {
                for (int i = 0; i < holders.Length && slot < 0; i++)
                {
                    if (ids[i] == id)
                    {
                        slot = i;
                    }
                }
            }

            if (slot < 0 && !string.IsNullOrEmpty(address))
            {
                for (int i = 0; i < holders.Length && slot < 0; i++)
                {
                    if (addresses[i] == address && (holders[i] == null || (isSilent != null && isSilent(holders[i]))))
                    {
                        slot = i;
                    }
                }
            }

            for (int i = 0; i < holders.Length && slot < 0; i++)
            {
                if (Free(i, now))
                {
                    slot = i;
                }
            }

            for (int i = 0; i < holders.Length && slot < 0; i++)
            {
                if (holders[i] == null)
                {
                    slot = i;
                }
            }

            if (slot < 0)
            {
                return -1;
            }

            replaced = holders[slot];
            holders[slot] = client;
            ids[slot] = id ?? string.Empty;
            addresses[slot] = address;
            return slot;
        }

        /// <summary>
        /// Ce téléphone s'en va. Sa place lui reste réservée un moment, sauf si « forget » est vrai
        /// (il va revenir prendre une autre place).
        /// </summary>
        public void Leave(T client, double now, bool forget)
        {
            int slot = SlotOf(client);
            if (slot < 0)
            {
                return;
            }

            holders[slot] = null;
            emptySince[slot] = now;
            if (forget)
            {
                ids[slot] = null;
                addresses[slot] = null;
            }
        }

        /// <summary>
        /// Place d'un téléphone à faire descendre : une place plus basse est libre. Renvoie -1 si
        /// les places sont déjà resserrées.
        /// </summary>
        public int NextToMoveDown(double now)
        {
            for (int i = 0; i < holders.Length; i++)
            {
                if (!Free(i, now))
                {
                    continue;
                }

                for (int j = i + 1; j < holders.Length; j++)
                {
                    if (holders[j] != null)
                    {
                        return j;
                    }
                }

                return -1;
            }

            return -1;
        }
    }
}
