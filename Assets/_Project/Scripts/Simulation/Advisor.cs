using System;

namespace IronCaravan.Simulation
{
    public enum AdviceKind
    {
        None, Boarding, Sell, SellEverything, BuyWagon, Buy, DepartWithCargo, DepartEmpty, // at a station
        StartDriving, Brake, Deliver, Cruise, BanditsComing, BackUp                        // on the line
    }

    /// <summary>One thing to do next, with the cargo and town it is about (-1 = none).</summary>
    public struct Advice : IEquatable<Advice>
    {
        public AdviceKind Kind;
        public int Cargo, Station;

        public bool Equals(Advice other) => Kind == other.Kind && Cargo == other.Cargo && Station == other.Station;
    }

    /// <summary>
    /// Tells a new player the single most useful next step. Pure rules, no state: the same situation always gives the
    /// same advice. O(cargo types * stations), zero allocation.
    /// </summary>
    public static class Advisor
    {
        private const float LastCallSeconds = 40f;
        private const float WagonPaysOffSeconds = 120f;

        public static Advice AtStation(CaravanSession s, bool boarding, bool canAddWagon)
        {
            if (boarding) return Make(AdviceKind.Boarding);
            int here = s.DockedStation, sell = -1, sellValue = 0;
            bool carrying = false;
            for (int c = 0; c < s.CargoTypeCount; c++)
            {
                if (s.Held(c) == 0) continue;
                carrying = true;
                int price = s.SellPrice(here, c), value = price * s.Held(c);
                BestTown(s, c, here, out int elsewhere);
                if ((s.Demands(here, c) || price >= elsewhere) && value > sellValue) { sellValue = value; sell = c; }
            }

            if (carrying && s.TimeLeft < LastCallSeconds) return Make(AdviceKind.SellEverything);
            if (sell >= 0) return Make(AdviceKind.Sell, sell, here);
            if (canAddWagon && s.TimeLeft > WagonPaysOffSeconds && s.Gold >= s.WagonCost * 3 / 2) return Make(AdviceKind.BuyWagon);
            if (s.TimeLeft >= LastCallSeconds)
                for (int c = 0; c < s.CargoTypeCount; c++)
                {
                    int price = s.BuyPrice(here, c);
                    if (s.Gold < price || s.CargoSpace < s.Cargo(c).Weight) continue;
                    BestTown(s, c, here, out int elsewhere);
                    if (elsewhere > price) return Make(AdviceKind.Buy);
                }

            int cargo = MostValuable(s, here, out int town);
            return cargo < 0 ? Make(AdviceKind.DepartEmpty) : Make(AdviceKind.DepartWithCargo, cargo, town);
        }

        /// <param name="speed">Metres per second along the track.</param>
        public static Advice OnTheLine(CaravanSession s, float speed, int nextStation, float distance)
        {
            if (s.HasCutWagons) return Make(AdviceKind.BackUp);
            if (s.BanditsIncoming) return Make(AdviceKind.BanditsComing, -1, nextStation);
            if (nextStation >= 0 && speed > 1f && distance < speed * speed / 7f + 8f) return Make(AdviceKind.Brake, -1, nextStation);
            if (Math.Abs(speed) < 0.3f) return Make(AdviceKind.StartDriving, -1, nextStation);

            int cargo = MostValuable(s, -1, out int town);
            return cargo < 0 ? Make(AdviceKind.Cruise, -1, nextStation) : Make(AdviceKind.Deliver, cargo, town);
        }

        /// <summary>Town that pays most for a cargo, leaving out <paramref name="except"/>.</summary>
        public static int BestTown(CaravanSession s, int cargo, int except, out int price)
        {
            int best = -1;
            price = 0;
            for (int i = 0; i < s.StationCount; i++)
            {
                if (i == except) continue;
                int p = s.SellPrice(i, cargo);
                if (p > price) { price = p; best = i; }
            }
            return best;
        }

        private static int MostValuable(CaravanSession s, int except, out int town)
        {
            int best = -1, bestValue = 0;
            town = -1;
            for (int c = 0; c < s.CargoTypeCount; c++)
            {
                if (s.Held(c) == 0) continue;
                int t = BestTown(s, c, except, out int price);
                if (price * s.Held(c) <= bestValue) continue;
                bestValue = price * s.Held(c);
                best = c;
                town = t;
            }
            return best;
        }

        private static Advice Make(AdviceKind kind, int cargo = -1, int station = -1) =>
            new Advice { Kind = kind, Cargo = cargo, Station = station };
    }
}
