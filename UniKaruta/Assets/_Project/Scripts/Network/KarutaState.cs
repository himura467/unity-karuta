using System;
using Fusion;

namespace UniKaruta.Scripts.Network
{
    public class KarutaState : NetworkBehaviour
    {
        public const int MaxCards = 128;
        private const float CountdownDurationSeconds = 3f;
        private const int LockoutDurationTicks = 30;
        private const int ReadingCueDelayTicks = 60;

        [Networked]
        public MatchPhase Phase { get; set; }

        [Networked]
        private TickTimer CountdownTimer { get; set; }

        [Networked]
        public int CardCount { get; set; }

        // -1 means no phrase is active
        [Networked]
        public int CurrentTargetCardId { get; set; }

        // The network tick at which all clients should fire the reading cue
        [Networked]
        public int ReadingCueTargetTick { get; set; }

        [Networked, Capacity(MaxCards)]
        public NetworkArray<PlayerRef> CardOwners { get; }

        [Networked, Capacity(PlayerRegistry.MaxPlayers)]
        public NetworkArray<int> PlayerScores { get; }

        [Networked, Capacity(PlayerRegistry.MaxPlayers)]
        public NetworkArray<int> PlayerLockoutUntilTick { get; }

        private PlayerRegistry _playerRegistry;
        private ChangeDetector _changeDetector;

        public event Action<MatchPhase> PhaseChanged;
        public event Action<int> ReadingCueFired;
        public event Action<int, int> PlayerScoreChanged;
        public event Action<int, bool> PlayerPenaltyChanged;
        public event Action<int, bool> CardTakenChanged;

        private int _lastFiredTargetCardId = -1;

        public override void Spawned()
        {
            _playerRegistry = GetComponent<PlayerRegistry>();
            _changeDetector = GetChangeDetector(ChangeDetector.Source.SimulationState);
            if (Object.HasStateAuthority)
            {
                CurrentTargetCardId = -1;
                ReadingCueTargetTick = -1;
            }
        }

        public override void Render()
        {
            foreach (var propertyName in _changeDetector.DetectChanges(this, out var previousBuffer, out var currentBuffer))
            {
                switch (propertyName)
                {
                    case nameof(Phase):
                        PhaseChanged?.Invoke(Phase);
                        break;
                    case nameof(PlayerScores):
                    {
                        var reader = GetArrayReader<int>(nameof(PlayerScores));
                        var previous = reader.Read(previousBuffer);
                        var current = reader.Read(currentBuffer);
                        for (var i = 0; i < current.Length; i++)
                        {
                            if (previous[i] != current[i])
                                PlayerScoreChanged?.Invoke(i, current[i]);
                        }
                        break;
                    }
                    case nameof(CardOwners):
                    {
                        var reader = GetArrayReader<PlayerRef>(nameof(CardOwners));
                        var previous = reader.Read(previousBuffer);
                        var current = reader.Read(currentBuffer);
                        for (var i = 0; i < current.Length; i++)
                        {
                            if (previous[i] != current[i])
                                CardTakenChanged?.Invoke(i, current[i] != PlayerRef.None);
                        }
                        break;
                    }
                }
            }

            for (var i = 0; i < PlayerRegistry.MaxPlayers; i++)
                PlayerPenaltyChanged?.Invoke(i, Runner.Tick < PlayerLockoutUntilTick[i]);
        }

        private void AdvanceToNextPhrase()
        {
            var start = CurrentTargetCardId < 0 ? 0 : (CurrentTargetCardId + 1) % CardCount;
            for (var i = 0; i < CardCount; i++)
            {
                var next = (start + i) % CardCount;
                if (CardOwners[next] == PlayerRef.None)
                {
                    CurrentTargetCardId = next;
                    ReadingCueTargetTick = Runner.Tick + ReadingCueDelayTicks;
                    return;
                }
            }
            // All cards have been taken
            CurrentTargetCardId = -1;
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority, TickAligned = false)]
        public void RpcTakeCard(int cardId, RpcInfo info = default)
        {
            if (Phase != MatchPhase.Reading) return;

            var player = info.Source;
            var playerIndex = player.AsIndex;
            if (playerIndex >= PlayerRegistry.MaxPlayers)
            {
                UnityEngine.Debug.LogError($"Player {player} has out-of-range index {playerIndex}");
                return;
            }
            if (Runner.Tick < PlayerLockoutUntilTick[playerIndex]) return;

            if (cardId < 0 || cardId >= CardCount)
            {
                UnityEngine.Debug.LogError($"Player {playerIndex} submitted out-of-range cardId {cardId}");
                return;
            }
            if (CardOwners[cardId] != PlayerRef.None) return;

            if (cardId == CurrentTargetCardId)
            {
                CardOwners.Set(cardId, player);
                PlayerScores.Set(playerIndex, PlayerScores[playerIndex] + 1);
                AdvanceToNextPhrase();
            }
            else
            {
                PlayerLockoutUntilTick.Set(playerIndex, Runner.Tick + LockoutDurationTicks);
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (!Runner.IsResimulation)
            {
                if (ReadingCueTargetTick >= 0 &&
                    Runner.Tick >= ReadingCueTargetTick &&
                    CurrentTargetCardId >= 0 &&
                    CurrentTargetCardId != _lastFiredTargetCardId)
                {
                    _lastFiredTargetCardId = CurrentTargetCardId;
                    ReadingCueFired?.Invoke(CurrentTargetCardId);
                }
            }

            if (!Object.HasStateAuthority) return;

            switch (Phase)
            {
                case MatchPhase.WaitingForPlayers when !_playerRegistry.IsBelowMinimumPlayers:
                    CountdownTimer = TickTimer.CreateFromSeconds(Runner, CountdownDurationSeconds);
                    Phase = MatchPhase.Countdown;
                    break;
                case MatchPhase.Countdown when CountdownTimer.Expired(Runner):
                    Phase = MatchPhase.Reading;
                    AdvanceToNextPhrase();
                    break;
                case MatchPhase.Reading when CurrentTargetCardId < 0:
                    Phase = MatchPhase.Finished;
                    break;
            }
        }
    }
}
