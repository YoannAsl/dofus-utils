namespace AtelierDofus.Core.Text;

public static class Rounding
{
    private const double MachineEpsilon = 2.220446049250313e-16;

    public static double Whole(double value) => Math.Floor(value + 0.5);

    public static double Cents(double value) => Whole((value + MachineEpsilon) * 100) / 100;
}
