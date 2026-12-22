namespace AtelierDofus.Core.Smithmagic;

internal sealed class DigitGlyph(string digit, string levels, double aspect)
{
    public const int Width = 12;
    public const int Height = 16;

    private readonly byte[] levels = [.. levels.Select(level => (byte)(Convert.ToInt32(level.ToString(), 16) * 17))];

    public static IReadOnlyList<DigitGlyph> All { get; } =
    [
        new("0", "0006cfdc510000beffffeb100bffa66bef905ffa10008fe27ff200002ff9afc000001efcdfa000000affdf7000000affef7000000affefc000000afecfc000000ffc7ff300003ff94ffc00009ff41bffc77dff8000affffffb000007bfe95000", 0.84),
        new("1", "0007dffa000006ffffff0000afffffff0000beaaffff00001300efff00000000dfff00000000dfff00000000dfff00000000efff00000000efff00000000effe00000000dffe00000003efff30005ceefffffda6bfffffffffff5feaabaaabe7", 0.65),
        new("2", "002afffe700004effffffa005effcbdfff80afe50008ffd018500003efe100000005ffb00000001cff500000019ffa00000008ffd10000006efd40000004efc40000004efd30000003effa0000005dfffebaabb6effffffffffe9edcedcbade7", 0.73),
        new("3", "2efffffffff27ffffffffff2157659fff930000005ff500000000cf800000000bffa0000000bffff9000000efbcffe8000020003fff7000000004ffd000000000fff000000000fff7f900000affbdffe957cffd219fffffffa00004afffb4000", 0.71),
        new("4", "00000008f800000000dff800000004fff80000008ffff8000008fffff800004ffb3ff80000bff00ff80008ff400ff8004ff8000ff800fff0003ff800fffa88dfffa48fffffffffff058888affd840000000ff8000000001ff8000000000df400", 0.85),
        new("5", "02dfffffff810afffffffff21cfd755557412ff8000000005ff5000000008ffe888810008ffffffff9002aca8abeffc100000004eff9000000009ffe000000005fff000000006fffae500005eff9fffecccfffc24afffffff8000048fff91000", 0.70),
        new("6", "00003df500000001dff40000000aff600000001ff700000000afd400000004fffc9a81000dfffffffb204ffeb77affe3aff800004ffbeff000000ffffff000000cffdff000000efe8ff800003ff91cffc77aefc200affffffb200008ceec8000", 0.75),
        new("7", "6ffffffffff8efffffffffff5987767bfff900000003ffe200000009ff900000001eff30000000bffa00000007ffe30000000effa00000006fff30000000dffb00000006fff40000000cffa00000005ffe20000002fff500000003ee70000000", 0.67),
        new("8", "0015aeda610001affffffa101dfe8229efd17ff900008ff76ff600006ff72cfd2001cfc206dfd89dfd5001dffffffc100bffeaaeff818ffd3001bff8eff400003ffefff100000fffdff700005ffe6effa559eff604dffffffd400028dded8200", 0.72),
        new("9", "001adfeda10000bffffffb201cfe735aefd19ff200007ff7eff000000ffdfff000000fffeff000002ffc8ffb4227dff81afffddffff0028fffefff800006856fff500000003ffb000000008ff300000003efe00000001dff800000002ef80000", 0.75),
    ];

    public string Digit => digit;

    public double DistanceFrom(byte[] seen, double seenAspect)
    {
        var difference = 0;
        for (var index = 0; index < levels.Length; index++) difference += Math.Abs(seen[index] - levels[index]);
        return difference / (255.0 * levels.Length) + 0.5 * Math.Abs(seenAspect - aspect);
    }
}
