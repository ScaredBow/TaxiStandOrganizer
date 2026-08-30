using TaxiStandOrganizer.Policy;

var tests = new (string Name, Action Run)[]
{
    ("radius includes its boundary", () =>
        Equal(true, TaxiStandPolicy.IsWithinRadiusSquared(40_000f, 200f))),

    ("radius excludes a point just outside its boundary", () =>
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(40_000.01f, 200f))),

    ("radius rejects a negative squared distance", () =>
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(-1f, 200f))),

    ("radius rejects non-numeric inputs", () =>
    {
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(float.NaN, 200f));
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(100f, float.NaN));
    }),

    ("invalid radius disables the catchment", () =>
    {
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(0f, 0f));
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(0f, -25f));
    }),

    ("out-of-range radius settings fail closed", () =>
    {
        Equal(false, TaxiStandPolicy.IsSupportedPickupRadius(int.MinValue));
        Equal(false, TaxiStandPolicy.IsSupportedPickupRadius(24));
        Equal(true, TaxiStandPolicy.IsSupportedPickupRadius(25));
        Equal(true, TaxiStandPolicy.IsSupportedPickupRadius(500));
        Equal(false, TaxiStandPolicy.IsSupportedPickupRadius(501));
        Equal(false, TaxiStandPolicy.IsSupportedPickupRadius(int.MaxValue));
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(0f, int.MaxValue));
    }),

    ("all supported radius boundaries are stable", VerifySupportedRadiusBoundaries),

    ("unassigned curb call is eligible", () =>
        Equal(true, TaxiStandPolicy.ShouldCancelPendingCurbRide(true, false, true))),

    ("assigned request is never cancelled", () =>
        Equal(false, TaxiStandPolicy.ShouldCancelPendingCurbRide(true, true, true))),

    ("disabled feature never cancels", () =>
        Equal(false, TaxiStandPolicy.ShouldCancelPendingCurbRide(false, false, true))),

    ("unsuppressed lane is never cancelled", () =>
        Equal(false, TaxiStandPolicy.ShouldCancelPendingCurbRide(true, false, false))),

    ("curb cancellation truth table has exactly one eligible state", VerifyCancellationTruthTable),

    ("fee cleanup restores only this mod's last write", () =>
    {
        Equal(true, TaxiStandPolicy.ShouldRestoreCrowdingFee(250, 100, 250));
        Equal(false, TaxiStandPolicy.ShouldRestoreCrowdingFee(100, 100, 250));
        Equal(false, TaxiStandPolicy.ShouldRestoreCrowdingFee(175, 100, 250));
    }),

    ("fee is unchanged below soft limit", () =>
        Equal((ushort)100, TaxiStandPolicy.ComputeCrowdingFee(100, 12, 12, 30, 150))),

    ("fee interpolates between limits", () =>
        Equal((ushort)175, TaxiStandPolicy.ComputeCrowdingFee(100, 21, 12, 30, 150))),

    ("fee reaches maximum at hard limit", () =>
        Equal((ushort)250, TaxiStandPolicy.ComputeCrowdingFee(100, 30, 12, 30, 150))),

    ("fee stays capped above hard limit", () =>
        Equal((ushort)250, TaxiStandPolicy.ComputeCrowdingFee(100, 500, 12, 30, 150))),

    ("fee never overflows ushort", () =>
        Equal(ushort.MaxValue, TaxiStandPolicy.ComputeCrowdingFee(ushort.MaxValue, 500, 1, 2, 400))),

    ("zero base fee remains zero", () =>
        Equal((ushort)0, TaxiStandPolicy.ComputeCrowdingFee(0, 500, 12, 30, 150))),

    ("negative inputs cannot create crowding pressure", () =>
    {
        Equal((ushort)100, TaxiStandPolicy.ComputeCrowdingFee(100, -1, 12, 30, 150));
        Equal((ushort)100, TaxiStandPolicy.ComputeCrowdingFee(100, 50, 12, 30, -1));
    }),

    ("bad hard limit is normalized", () =>
        Equal((ushort)200, TaxiStandPolicy.ComputeCrowdingFee(100, 11, 10, 5, 100))),

    ("maximum integer soft limit cannot overflow normalization", () =>
        Equal(
            (ushort)100,
            TaxiStandPolicy.ComputeCrowdingFee(100, int.MaxValue, int.MaxValue, int.MaxValue, 150))),

    ("maximum integer markup saturates safely", () =>
        Equal(
            ushort.MaxValue,
            TaxiStandPolicy.ComputeCrowdingFee(100, 30, 12, 30, int.MaxValue))),

    ("half-unit crowding fee rounds away from zero", () =>
        Equal((ushort)2, TaxiStandPolicy.ComputeCrowdingFee(1, 1, 0, 2, 100))),

    ("crowding fee is monotonic and bounded across supported settings", VerifyFeeInvariants),
};

int failures = 0;
foreach ((string name, Action run) in tests)
{
    try
    {
        run();
        Console.WriteLine($"PASS  {name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL  {name}: {exception.Message}");
    }
}

Console.WriteLine($"{tests.Length - failures}/{tests.Length} policy tests passed.");
return failures == 0 ? 0 : 1;

static void Equal<T>(T expected, T actual)
    where T : notnull
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"Expected {expected}; got {actual}.");
    }
}

static void VerifySupportedRadiusBoundaries()
{
    for (int radius = 25; radius <= 500; radius += 25)
    {
        float boundarySquared = radius * radius;
        Equal(true, TaxiStandPolicy.IsWithinRadiusSquared(boundarySquared, radius));
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(boundarySquared + 1f, radius));
    }
}

static void VerifyCancellationTruthTable()
{
    int eligibleStates = 0;

    foreach (bool featureEnabled in new[] { false, true })
    {
        foreach (bool hasAssignedRequest in new[] { false, true })
        {
            foreach (bool laneIsSuppressed in new[] { false, true })
            {
                bool actual = TaxiStandPolicy.ShouldCancelPendingCurbRide(
                    featureEnabled,
                    hasAssignedRequest,
                    laneIsSuppressed);
                bool expected = featureEnabled && !hasAssignedRequest && laneIsSuppressed;
                Equal(expected, actual);

                if (actual)
                {
                    eligibleStates++;
                }
            }
        }
    }

    Equal(1, eligibleStates);
}

static void VerifyFeeInvariants()
{
    ushort[] baseFees = { 1, 100, 10_000, ushort.MaxValue };
    int[] softLimits = { 0, 1, 12, 100 };
    int[] hardLimits = { 2, 30, 200 };
    int[] markups = { 0, 25, 150, 400 };

    foreach (ushort baseFee in baseFees)
    {
        foreach (int softLimit in softLimits)
        {
            foreach (int hardLimit in hardLimits)
            {
                foreach (int markup in markups)
                {
                    ushort previous = baseFee;

                    for (int waiting = 0; waiting <= 250; waiting++)
                    {
                        ushort actual = TaxiStandPolicy.ComputeCrowdingFee(
                            baseFee,
                            waiting,
                            softLimit,
                            hardLimit,
                            markup);

                        if (actual < baseFee)
                        {
                            throw new InvalidOperationException(
                                $"Fee {actual} fell below base {baseFee} for queue {waiting}.");
                        }

                        if (actual < previous)
                        {
                            throw new InvalidOperationException(
                                $"Fee decreased from {previous} to {actual} as the queue grew to {waiting}.");
                        }

                        previous = actual;
                    }
                }
            }
        }
    }
}
