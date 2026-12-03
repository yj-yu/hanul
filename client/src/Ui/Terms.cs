namespace Hanul.Client.Ui;

/// <summary>
/// The game's words explained where they appear (ui-principles 5): a short line per term, and a helper that adds the
/// lines for the terms a tooltip mentions, so a player who does not know "사기" or "측면" learns it on the spot.
/// </summary>
public static class Terms
{
    private static readonly (string Term, string Meaning)[] Glossary =
    {
        ("사기", "사기: 버티는 마음. 40 아래면 흔들리고 20 아래면 무너져 달아난다"),
        ("측면", "측면: 정면 60도 밖. 옆을 치면 +2, 등 뒤를 치면 +4 피해"),
        ("돌격", "돌격: 기병이 달려와 처음 부딪칠 때의 덤 피해. 창병과 방진이 반으로 꺾는다"),
        ("창병", "창병: 말 탄 적에게 +4 피해, 돌격을 반으로 꺾는다"),
        ("화살", "화살: 멀리서 쏜다. 산개는 덜 맞고 방진은 더 맞는다"),
        ("피로", "피로: 오래 움직이면 쌓이고 멈춰 쉬면 풀린다"),
        ("군량", "군량: 며칠 버틸지. 바닥나면 사기가 무너진다"),
        ("질서", "질서: 고을이 얼마나 잘 다스려지는가. 50 아래면 세금이 줄고, 20 아래면 반란이 일 수 있고, 5 이하면 다른 나라로 넘어갈 수 있다. 60 이상이면 고을이 더 빨리 자란다"),
        ("권위", "권위: 날마다 쌓이는 군주의 영향력. 법을 한 단계 고치거나 칙령을 내릴 때 쓴다"),
        ("위신", "위신: 가문의 이름값. 해마다 어른 수, 다스리는 자리, 가보만큼 쌓이고, 야망을 이루거나 큰 공을 세우면 오른다"),
        ("명망", "명망: 영웅의 이름값. 높을수록 의뢰와 천거, 혼담이 들어온다"),
    };

    /// <summary>The explanation of one term, or null.</summary>
    public static string? Explain(string term)
    {
        foreach ((string t, string meaning) in Glossary)
        {
            if (t == term)
            {
                return Loc.T(meaning);
            }
        }

        return null;
    }

    /// <summary>The tooltip followed by a line for each glossary term it mentions (Korean or English source text).</summary>
    public static string Annotate(string tip, params string[] terms)
    {
        ArgumentNullException.ThrowIfNull(tip);
        var lines = new List<string> { tip };
        foreach (string term in terms)
        {
            if (Explain(term) is { } line)
            {
                lines.Add(", " + line);
            }
        }

        return string.Join('\n', lines);
    }
}
