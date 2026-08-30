using TaxiStandOrganizer.Policy;

var tests = new (string Name, Action Run)[]
{
    ("radius includes its boundary", () =>
        Equal(true, TaxiStandPolicy.IsWithinRadiusSquared(40_000f, 200f))),

    ("invalid radius disables the catchment", () =>
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(0f, 0f))),

    ("unassigned curb call is eligible", () =>
        Equal(true, TaxiStandPolicy.ShouldCancelPendingCurbRide(true, false, true))),

    ("assigned request is never cancelled", () =>
        Equal(false, TaxiStandPolicy.ShouldCancelPendingCurbRide(true, true, true))),

    ("disabled feature never cancels", () =>
        Equal(false, TaxiStandPolicy.ShouldCancelPendingCurbRide(false, false, true))),

    ("unsuppressed lane is never cancelled", () =>
        Equal(false, TaxiStandPolicy.ShouldCancelPendingCurbRide(true, false, false))),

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

    ("bad hard limit is normalized", () =>
        Equal((ushort)200, TaxiStandPolicy.ComputeCrowdingFee(100, 11, 10, 5, 100))),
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
