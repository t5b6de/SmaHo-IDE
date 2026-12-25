using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.Helper
{
    /// <summary>Verwaltet die vergebenen IDs je <see cref="GatePool"/>.</summary>
    internal class IdManager
    {
        // Index = ID, true = verwendet, false = frei
        private readonly Dictionary<GatePool, bool[]> _usedIds = [];

        private bool[] GetPool(GateType type)
        {
            var pool = GatePool.Get(type);
            if (!_usedIds.TryGetValue(pool, out var ids))
                _usedIds.Add(pool, ids = new bool[pool.Count]);

            return ids;
        }

        /// <summary>
        /// Gibt eine freie ID für ein Gatter der angegebenen Art zurück
        /// </summary>
        /// <param name="id"> Größer gleich 0: Wunsch-ID, beim laden, kleiner 0 nächste freie.</param>
        /// <param name="type">GateTyp, für die diese ID ermittelt und reserviert werden soll</param>
        /// <returns>Nächste/Gewünschte Gate-ID, -1 wenn nichts frei.</returns>
        /// <exception cref="ArgumentException">Typ ohne ID auf dem Controller.</exception>
        public int GetId(int id, GateType type)
        {
            bool[] dst = GetPool(type);

            if (id < 0) // nächste Freie erhalten
            {
                for (int i = 0; i < dst.Length; i++)
                {
                    if (dst[i])
                        continue;

                    dst[i] = true;
                    return i;
                }

                return -1;
            }
            else // Spezifische ID erhalten
            {
                if (id >= dst.Length || dst[id])
                    return -1;

                dst[id] = true;
                return id;
            }
        }

        public bool FreeId(int id, GateType type)
        {
            bool[] dst = GetPool(type);

            if (id < 0 || id >= dst.Length || !dst[id])
                return false;

            dst[id] = false;
            return true;
        }
    }
}
