namespace Unomata.Core;

/// <summary>
/// Single-use, single-threaded hacking session. Time advances only through Tick.
/// Inputs/configuration and mutable output snapshots never share authoritative storage.
/// Event callbacks may query and subscribe, but may not invoke mutating session methods.
/// Subscriber exceptions are reported after all notifications for the committed transition.
/// </summary>
public sealed class HackSession
{
    private enum Lifecycle { Created, Active, Ended }

    private readonly HackDifficultyConfig _config;
    private readonly Random _random;
    private Lifecycle _lifecycle;
    private SessionState _state = new();
    private CardData _currentCard = new() { Type = CardType.Empty };
    private CardData[] _options = Array.Empty<CardData>();
    private bool _isDeadlock;
    private bool _isDispatching;
    private int _chainCount;
    private int _maxPot;
    private int _overflowCount;
    private bool _isMaxLatched;
    private double _timeRemaining;

    public bool IsActive => _lifecycle == Lifecycle.Active;
    public int ChainCount => _chainCount;
    public int BasePot => _config.TargetChainCount;
    public int MaxPot => _maxPot;
    public int OverflowCount => _overflowCount;
    public bool IsMaxLatched => _isMaxLatched;
    public float TimeRemaining => (float)_timeRemaining;
    public CardData CurrentCard => CopyCard(_currentCard);
    public CardData[] CurrentOptions => CopyOptions();
    public ChainDirection CurrentDirection => _state.Direction;

    public event Action<CardData, CardData[], bool>? OnNewRound;
    public event Action<int>? OnChainSuccess;
    public event Action<int>? OnChainFailed;
    public event Action<int>? OnTimeUp;
    public event Action<int>? OnMaxReached;
    public event Action<int>? OnOverflow;
    public event Action<ChainDirection>? OnDirectionChanged;
    public event Action<HackResult>? OnSessionEnd;

    public HackSession(HackDifficultyConfig config) : this(config, new Random()) { }

    /// <summary>The caller must not use the injected Random concurrently or for unrelated draws.</summary>
    public HackSession(HackDifficultyConfig config, Random random)
    {
        if (config is null) throw new ArgumentNullException(nameof(config));
        _random = random ?? throw new ArgumentNullException(nameof(random));
        _config = CopyAndValidate(config);
        _maxPot = BasePot;
        _timeRemaining = _config.TotalTime;
    }

    /// <summary>Starts once. Repeated Start, including after completion, has no effect.</summary>
    public void Start()
    {
        RejectReentry();
        if (_lifecycle != Lifecycle.Created) return;
        var round = OptionGenerator.Generate(_state, _config, _random);
        _options = round.Options;
        _isDeadlock = round.IsDeadlock;
        _lifecycle = Lifecycle.Active;
        Dispatch(NotifyRound);
    }

    /// <summary>Inactive calls do nothing. Active negative/nonfinite dt is an argument error.</summary>
    public void Tick(float deltaTime)
    {
        RejectReentry();
        if (!IsActive) return;
        if (!IsFinite(deltaTime) || deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Time step must be finite and nonnegative.");
        if (deltaTime == 0) return;

        // Respect the public remaining-time boundary even if converting double to float rounded down.
        if (deltaTime >= TimeRemaining)
        {
            _timeRemaining = 0;
            End(EndReason.TimeUp);
            return;
        }
        _timeRemaining -= deltaTime;
    }

    /// <summary>Consumes the current round only. An out-of-range index is not a wrong-card penalty.</summary>
    public void SelectOption(int optionIndex)
    {
        RejectReentry();
        if (!IsActive) return;
        if (optionIndex < 0 || optionIndex >= _options.Length)
            throw new ArgumentOutOfRangeException(nameof(optionIndex));

        var chosen = _options[optionIndex];
        if (!CardChainRules.IsValidNext(chosen, _state))
        {
            End(EndReason.WrongCard);
            return;
        }

        // Prepare the entire transition before publishing state or calling any subscriber.
        var nextState = new SessionState
        {
            LastColor = _state.LastColor,
            LastNumber = _state.LastNumber,
            Direction = _state.Direction
        };
        var nextChain = checked(_chainCount + 1);
        CardChainRules.ApplyPrev(chosen, nextState);
        var nextMax = _maxPot;
        if (!_isMaxLatched)
        {
            if (chosen.Type == CardType.Reverse) nextMax = checked(nextMax + 1);
            else if (chosen.Type == CardType.Wild) nextMax = checked(nextMax + 4);
        }
        var reachedNow = !_isMaxLatched && nextChain >= nextMax;
        var nextLatched = _isMaxLatched || reachedNow;
        var overflowNow = _isMaxLatched && nextChain > nextMax;
        var nextOverflow = overflowNow ? checked(_overflowCount + 1) : _overflowCount;
        var directionChanged = nextState.Direction != _state.Direction;
        var round = OptionGenerator.Generate(nextState, _config, _random);

        _state = nextState;
        _currentCard = chosen;
        _options = round.Options;
        _isDeadlock = round.IsDeadlock;
        _chainCount = nextChain;
        _maxPot = nextMax;
        _isMaxLatched = nextLatched;
        _overflowCount = nextOverflow;

        Dispatch(errors =>
        {
            Notify(OnChainSuccess, _chainCount, errors);
            if (directionChanged) Notify(OnDirectionChanged, _state.Direction, errors);
            if (reachedNow) Notify(OnMaxReached, _maxPot, errors);
            if (overflowNow) Notify(OnOverflow, _overflowCount, errors);
            NotifyRound(errors);
        });
    }

    /// <summary>Ends an active session without a Core penalty; repeated/inactive calls do nothing.</summary>
    public void Surrender()
    {
        RejectReentry();
        if (IsActive) End(EndReason.Surrender);
    }

    private void End(EndReason reason)
    {
        var result = new HackResult(_chainCount, BasePot, _maxPot, _overflowCount, _isMaxLatched, reason);
        _lifecycle = Lifecycle.Ended;
        Dispatch(errors =>
        {
            if (reason == EndReason.WrongCard) Notify(OnChainFailed, _chainCount, errors);
            else if (reason == EndReason.TimeUp) Notify(OnTimeUp, _chainCount, errors);
            Notify(OnSessionEnd, result, errors);
        });
    }

    private void RejectReentry()
    {
        if (_isDispatching)
            throw new InvalidOperationException("Session writes are not allowed during event delivery. Submit input after the call returns.");
    }

    private void Dispatch(Action<List<Exception>> notifications)
    {
        var errors = new List<Exception>();
        _isDispatching = true;
        try
        {
            notifications(errors);
        }
        finally
        {
            _isDispatching = false;
        }
        if (errors.Count != 0)
            throw new AggregateException("Session state was committed, but one or more event subscribers failed.", errors);
    }

    private static void Notify<T>(Action<T>? handlers, T value, List<Exception> errors)
    {
        if (handlers is null) return;
        foreach (Action<T> handler in handlers.GetInvocationList())
        {
            try { handler(value); }
            catch (Exception error) { errors.Add(error); }
        }
    }

    private void NotifyRound(List<Exception> errors)
    {
        var handlers = OnNewRound;
        if (handlers is null) return;
        foreach (Action<CardData, CardData[], bool> handler in handlers.GetInvocationList())
        {
            try { handler(CopyCard(_currentCard), CopyOptions(), _isDeadlock); }
            catch (Exception error) { errors.Add(error); }
        }
    }

    private CardData[] CopyOptions()
    {
        var copy = new CardData[_options.Length];
        for (var i = 0; i < copy.Length; i++) copy[i] = CopyCard(_options[i]);
        return copy;
    }

    private static CardData CopyCard(CardData card) =>
        new() { Type = card.Type, Color = card.Color, Number = card.Number };

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private static HackDifficultyConfig CopyAndValidate(HackDifficultyConfig source)
    {
        var config = new HackDifficultyConfig
        {
            OptionCount = source.OptionCount,
            TargetChainCount = source.TargetChainCount,
            TotalTime = source.TotalTime,
            SolvableRate = source.SolvableRate,
            WildAppearRate = source.WildAppearRate
        };
        if (config.OptionCount < 3 || config.OptionCount > 5)
            throw new ArgumentOutOfRangeException(nameof(source.OptionCount), "Option count must be 3, 4 or 5.");
        if (config.TargetChainCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(source.TargetChainCount), "Base pot must be positive.");
        if (!IsFinite(config.TotalTime) || config.TotalTime <= 0)
            throw new ArgumentOutOfRangeException(nameof(source.TotalTime), "Total time must be finite and positive.");
        if (!IsFinite(config.SolvableRate) || config.SolvableRate < 0 || config.SolvableRate > 1)
            throw new ArgumentOutOfRangeException(nameof(source.SolvableRate), "Probability must be finite and in [0,1].");
        if (!IsFinite(config.WildAppearRate) || config.WildAppearRate < 0 || config.WildAppearRate > 1)
            throw new ArgumentOutOfRangeException(nameof(source.WildAppearRate), "Probability must be finite and in [0,1].");
        return config;
    }
}
