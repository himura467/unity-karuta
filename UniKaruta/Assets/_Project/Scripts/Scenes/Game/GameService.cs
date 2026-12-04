using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Fusion;
using R3;
using UniKaruta.Framework.Scripts.Scene;
using UniKaruta.Scripts.Data;
using UniKaruta.Scripts.Network;
using UniKaruta.Scripts.Scenes.Game.Network;

namespace UniKaruta.Scripts.Scenes.Game
{
    public class GameService : AbstractSceneService
    {
        private readonly NetworkRunner _runner;
        private KarutaState _state;

        private readonly Subject<int> _readingCueFired = new();
        private readonly ReactiveProperty<int>[] _playerScores;
        private readonly ReactiveProperty<bool>[] _playerPenalties;
        private readonly ReactiveProperty<bool>[] _cardsTaken;

        public GameService(NetworkRunner runner)
        {
            _runner = runner;
            _playerScores = new ReactiveProperty<int>[PlayerRegistry.MaxPlayers];
            _playerPenalties = new ReactiveProperty<bool>[PlayerRegistry.MaxPlayers];
            for (var i = 0; i < PlayerRegistry.MaxPlayers; i++)
            {
                _playerScores[i] = new ReactiveProperty<int>();
                _playerPenalties[i] = new ReactiveProperty<bool>();
            }
            _cardsTaken = new ReactiveProperty<bool>[KarutaState.MaxCards];
            for (var i = 0; i < KarutaState.MaxCards; i++)
                _cardsTaken[i] = new ReactiveProperty<bool>();
        }

        public Observable<int> OnReadingCueFired => _readingCueFired;
        public Observable<int> GetPlayerScore(int playerId) => _playerScores[playerId];
        public Observable<bool> GetPlayerPenalty(int playerId) => _playerPenalties[playerId];
        public Observable<bool> GetCardTaken(int cardId) => _cardsTaken[cardId];

        private void HandleReadingCueFired(int cardId) => _readingCueFired.OnNext(cardId);
        private void HandlePlayerScoreChanged(int playerId, int score) => _playerScores[playerId].Value = score;
        private void HandlePlayerPenaltyChanged(int playerId, bool isInPenalty) => _playerPenalties[playerId].Value = isInPenalty;
        private void HandleCardTakenChanged(int cardId, bool isTaken) => _cardsTaken[cardId].Value = isTaken;

        public void SpawnMatchState(NetworkObject matchStatePrefab)
        {
            if (!_runner.IsSharedModeMasterClient) return;
            _runner.Spawn(matchStatePrefab);
        }

        public async UniTask WaitForMatchStateAsync(CancellationToken cancelToken)
        {
            var states = new List<KarutaState>();
            await UniTask.WaitUntil(() =>
            {
                _runner.GetAllBehaviours(states);
                return states.Count > 0;
            }, cancellationToken: cancelToken);
            _state = states[0];
            _state.ReadingCueFired += HandleReadingCueFired;
            _state.PlayerScoreChanged += HandlePlayerScoreChanged;
            _state.PlayerPenaltyChanged += HandlePlayerPenaltyChanged;
            _state.CardTakenChanged += HandleCardTakenChanged;
        }

        public void SpawnCards(NetworkObject cardPrefab, IReadOnlyList<CardData> cards)
        {
            if (!_state.Object.HasStateAuthority) return;
            for (var i = 0; i < cards.Count; i++)
            {
                var cardId = i;
                _runner.Spawn(cardPrefab, onBeforeSpawned: (runner, obj) =>
                {
                    obj.GetComponent<NetworkCard>().CardId = cardId;
                });
            }
            _state.CardCount = cards.Count;
        }

        public async UniTask WaitForCardsAsync(CancellationToken cancelToken)
        {
            await UniTask.WaitUntil(() =>
            {
                var cards = _runner.GetAllBehaviours<NetworkCard>();
                return _state.CardCount > 0 && cards.Count == _state.CardCount;
            }, cancellationToken: cancelToken);
        }

        public IEnumerable<int> GetActivePlayerIds()
        {
            foreach (var player in _runner.ActivePlayers)
                yield return player.AsIndex;
        }

        public IEnumerable<int> GetSpawnedCardIds()
        {
            foreach (var card in _runner.GetAllBehaviours<NetworkCard>())
                yield return card.CardId;
        }

        public void TakeCard(int cardId) => _state.RpcTakeCard(cardId);

        public override void Dispose()
        {
            if (_state != null)
            {
                _state.ReadingCueFired -= HandleReadingCueFired;
                _state.PlayerScoreChanged -= HandlePlayerScoreChanged;
                _state.PlayerPenaltyChanged -= HandlePlayerPenaltyChanged;
                _state.CardTakenChanged -= HandleCardTakenChanged;
            }
            _readingCueFired.Dispose();
            foreach (var score in _playerScores) score.Dispose();
            foreach (var penalty in _playerPenalties) penalty.Dispose();
            foreach (var taken in _cardsTaken) taken.Dispose();
            base.Dispose();
        }
    }
}
