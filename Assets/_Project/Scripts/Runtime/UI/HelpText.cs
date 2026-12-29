using IronCaravan.Simulation;
using UnityEngine;

namespace IronCaravan.Runtime.UI
{
    /// <summary>Everything the game says to a new player, in English and Turkish. The choice is remembered.</summary>
    public static class HelpText
    {
        private const string Key = "IronCaravan.HelpTurkish";
        private static int _turkish = -1;

        public static bool Turkish
        {
            get
            {
                if (_turkish < 0) _turkish = PlayerPrefs.GetInt(Key, Application.systemLanguage == SystemLanguage.Turkish ? 1 : 0);
                return _turkish == 1;
            }
            set
            {
                _turkish = value ? 1 : 0;
                PlayerPrefs.SetInt(Key, _turkish);
            }
        }

        private static string T(string english, string turkish) => Turkish ? turkish : english;

        public static string LanguageButton => Turkish ? "Help language: Türkçe" : "Help language: English";
        public static string GuideTitle => T("WHAT TO DO NOW", "ŞİMDİ NE YAPMALI?");
        public static string BriefingTitle => T("YOUR JOB", "NE YAPACAKSIN?");
        public static string BriefingStart => T("Let's go!", "Başla!");

        public static string BriefingStory => T(
            "1887. A great earthquake cut the cities off from each other. You are Nevra Demirci, and you drive Black Devotion, your grandfather's train. Trade between the towns and bring them back together.",
            "Yıl 1887. Büyük deprem şehirleri birbirinden kopardı. Sen Nevra Demirci'sin ve dedenden kalan Kara Sadakat (Black Devotion) trenini sürüyorsun. Kasabalar arasında mal taşı, onları yeniden birbirine bağla.");

        public static string BriefingGoal(string gold) => T(
            "GOAL:  earn " + gold + " before the 5 minutes run out.",
            "HEDEF:  5 dakika dolmadan " + gold + " kazan.");

        public static string StepTitle(int step)
        {
            switch (step)
            {
                case 0: return T("1. Buy cheap", "1. Ucuza al");
                case 1: return T("2. Drive", "2. Treni sür");
                case 2: return T("3. Sell high", "3. Pahalıya sat");
                default: return T("4. Repeat", "4. Tekrarla");
            }
        }

        public static string StepBody(int step)
        {
            switch (step)
            {
                case 0: return T("At a station press Auto Load. It buys the goods that earn the most.", "İstasyonda Auto Load düğmesine bas. En kârlı malları kendisi alır.");
                case 1: return T("Hold W to go. Press S to slow down before a station. The train docks by itself.", "W ile git. İstasyona gelmeden S ile yavaşla. Tren kendi yanaşır.");
                case 2: return T("When a town WANTS your goods, press Sell all. Passengers pay you too.", "Malının yanında WANTED yazıyorsa Sell all'a bas. Yolcular da para öder.");
                default: return T("More gold buys more wagons, and more wagons carry more goods.", "Kazandığın parayla vagon al. Çok vagon, çok mal demek.");
            }
        }

        public static string BriefingTip => T(
            "Lost? The box at the top left always tells you the next step.",
            "Kafan karışırsa sol üstteki kutuya bak, her zaman sıradaki adımı söyler.");

        public static string For(in Advice a, CaravanSession s)
        {
            string town = a.Station >= 0 ? s.StationName(a.Station) : "";
            string cargo = a.Cargo >= 0 ? Cargo(s.Cargo(a.Cargo).Name) : "";
            switch (a.Kind)
            {
                case AdviceKind.Boarding: return T("Passengers are getting on. Wait, or press E to skip.", "Yolcular biniyor. Bekle ya da E'ye basıp geç.");
                case AdviceKind.Sell: return T("SELL: this town wants " + cargo + ". Press Sell all in its row.", "SAT: Bu kasaba " + cargo + " istiyor. O satırdaki Sell all'a bas.");
                case AdviceKind.SellEverything: return T("Time is almost up! Press Sell All to turn your goods into gold.", "Süre bitiyor! Sell All'a bas, bütün malını paraya çevir.");
                case AdviceKind.BuyWagon: return T("You have plenty of gold. Press Buy Wagon to carry more.", "Paran çok. Buy Wagon'a bas, daha çok mal taşı.");
                case AdviceKind.Buy: return T("BUY: press Auto Load. It fills the train with goods that earn the most.", "AL: Auto Load'a bas. Treni en kârlı mallarla doldurur.");
                case AdviceKind.DepartWithCargo: return T("GO: press W. Take your " + cargo + " to " + town + ".", "YOLA ÇIK: W'ye bas. " + cargo + " yükünü " + town + " kasabasına götür.");
                case AdviceKind.DepartEmpty: return T("GO: press W. Passengers pay when you bring them to their town.", "YOLA ÇIK: W'ye bas. Yolcular kasabalarına varınca para öder.");
                case AdviceKind.StartDriving: return T("Hold W to drive. Next town: " + town + ".", "W'ye basılı tut, tren gitsin. Sıradaki kasaba: " + town + ".");
                case AdviceKind.Brake: return T("SLOW DOWN: press S to stop at " + town + ".", "YAVAŞLA: S'ye bas, " + town + " istasyonunda dur.");
                case AdviceKind.Deliver: return T("Your " + cargo + " sells best at " + town + ". You can stop at towns on the way.", cargo + " en çok " + town + " kasabasında para eder. Yolda diğer kasabalara da uğra.");
                case AdviceKind.Cruise: return T("Drive on to " + town + " and buy goods there.", town + " kasabasına git, oradan mal al.");
                case AdviceKind.BanditsComing: return T("BANDITS! Reach " + town + " and stop there to be safe.", "HAYDUTLAR! " + town + " istasyonuna yetiş, orada güvendesin.");
                case AdviceKind.BackUp: return T("Wagons lost! Stop, then hold S to back up until they couple.", "Vagonların koptu! Dur, sonra S'ye basılı tut ve geri gidip bağla.");
                default: return "";
            }
        }

        /// <summary>The market is in English, so Turkish help shows both names.</summary>
        private static string Cargo(string name)
        {
            if (!Turkish) return name;
            switch (name)
            {
                case "Coal": return "Coal (kömür)";
                case "Timber": return "Timber (kereste)";
                case "Grain": return "Grain (tahıl)";
                case "Salt": return "Salt (tuz)";
                case "Lamp Oil": return "Lamp Oil (lamba yağı)";
                case "Copper": return "Copper (bakır)";
                case "Machinery": return "Machinery (makine)";
                case "Spice": return "Spice (baharat)";
                default: return name;
            }
        }
    }
}
