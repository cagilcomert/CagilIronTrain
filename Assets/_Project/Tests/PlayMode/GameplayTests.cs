using System.Collections;
using IronCaravan.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace IronCaravan.Tests
{
    /// <summary>Plays the real scene: docking, raids, rewind consistency and switches.</summary>
    public class GameplayTests
    {
        private GameManager _game;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            yield return SceneManager.LoadSceneAsync("IronCaravanDemo");
            yield return null;
            _game = Object.FindAnyObjectByType<GameManager>();
            Assert.IsNotNull(_game, "Run Iron Caravan > Build Demo Scene first.");
            _game.StartRun();
            yield return null;
        }

        [UnityTest]
        public IEnumerator NewRun_StartsDocked_ThenDeparts()
        {
            Assert.AreEqual(GameManager.State.Docked, _game.Current);
            Assert.AreEqual(0, _game.DockedStation);
            _game.Depart();
            yield return null;
            Assert.AreEqual(GameManager.State.Playing, _game.Current);
        }

        [UnityTest]
        public IEnumerator Raid_ThenRewind_PutsTheWagonsBack()
        {
            _game.Depart();
            int wagons = _game.Train.WagonCount;
            float capacity = _game.Session.CargoCapacity;
            yield return new WaitForSeconds(0.5f); // the compass records the whole train

            _game.RaidTrain();
            Assert.IsTrue(_game.Train.HasLostWagons);
            Assert.Less(_game.Train.WagonCount, wagons);
            Assert.Less(_game.Session.CargoCapacity, capacity);

            yield return new WaitForSeconds(0.2f);
            var compass = Object.FindAnyObjectByType<TimeCompassRecorder>();
            compass.RewindHeld = true;
            yield return new WaitForSeconds(0.5f);
            compass.RewindHeld = false;

            Assert.IsFalse(_game.Train.HasLostWagons);
            Assert.AreEqual(wagons, _game.Train.WagonCount);
            Assert.AreEqual(capacity, _game.Session.CargoCapacity, 0.001f);
        }

        [UnityTest]
        public IEnumerator Compass_RewindsTheWholeTenSeconds()
        {
            _game.Depart();
            var locomotive = Object.FindAnyObjectByType<LocomotiveController>();
            var compass = Object.FindAnyObjectByType<TimeCompassRecorder>();
            compass.ClearHistory();
            float start = locomotive.Distance;
            for (float t = 0f; t < 9f; t += Time.deltaTime)
            {
                locomotive.MoveTo(start + t * 0.1f); // creep forward, out of reach of the next station
                yield return null;
            }

            compass.RewindHeld = true;
            yield return new WaitForSeconds(5.2f);
            compass.RewindHeld = false;
            Assert.AreEqual(start, locomotive.Distance, 0.1f);
        }

        [UnityTest]
        public IEnumerator ArmoredWagon_BetweenTwoWagons_StopsTheCut()
        {
            Assert.IsTrue(_game.Train.InsertArmoredWagon());
            _game.Depart();
            yield return null;
            _game.RaidTrain();
            Assert.IsFalse(_game.Train.HasLostWagons);
        }

        [UnityTest]
        public IEnumerator Switch_ChangesTheRoute_WithoutMovingTheTrain()
        {
            _game.Depart();
            yield return null;
            Vector3 before = _game.TrainPosition;
            float length = _game.Track.Length;

            _game.SetSwitch(0, true);
            yield return null;
            yield return null;

            Assert.IsTrue(_game.Track.IsOn(0));
            Assert.Greater(Mathf.Abs(_game.Track.Length - length), 0.5f); // the route has a different length now
            Assert.Less(Vector3.Distance(before, _game.TrainPosition), 0.05f);
        }
    }
}
