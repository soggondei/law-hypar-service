using Elements;
using Elements.Geometry;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCors(o =>
    o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
app.UseCors();

app.MapGet("/health", () => "ok");

app.MapPost("/generate", (LawReviewInput input) =>
{
    if (input.대지면적 <= 0 || input.건폐율 <= 0 || input.층수 <= 0)
        return Results.BadRequest(new { error = "대지면적·건폐율·층수는 0보다 커야 합니다." });

    var model = new Model();

    // 건축 가능 면적 계산
    var 건축면적 = input.대지면적 * (input.건폐율 / 100.0);
    var 가로 = input.대지가로 > 0 ? input.대지가로 : Math.Sqrt(건축면적);
    var 세로 = input.대지세로 > 0 ? input.대지세로 : 건축면적 / 가로;
    var 층고 = input.용도.Contains("주거") || input.용도.Contains("아파트") ? 2.9 : 3.3;

    // 건물 외곽 폴리곤 (원점 기준)
    var 건물외곽 = new Polygon(new Vector3[]
    {
        new(0, 0, 0),
        new(가로, 0, 0),
        new(가로, 세로, 0),
        new(0, 세로, 0),
    });
    var profile = new Profile(건물외곽);

    for (int i = 0; i < input.층수; i++)
    {
        double t = (double)i / Math.Max(input.층수 - 1, 1);
        var mat = new Material($"Floor{i + 1}",
            new Color(0.2 + t * 0.2, 0.45 + t * 0.2, 0.85, 0.65));
        var transform = new Transform(new Vector3(0, 0, i * 층고));
        var floor = new Floor(profile, 0.15, transform, mat);
        model.AddElement(floor);
    }

    var hyparJson = model.ToJson();
    var svg = BuildSvg(input, 가로, 세로, 건축면적, 층고);

    return Results.Ok(new
    {
        svg,
        hyparJson,
        stats = new
        {
            건축면적  = Math.Round(건축면적, 1),
            연면적    = Math.Round(건축면적 * input.층수, 1),
            층수      = input.층수,
            층고,
            총높이    = Math.Round(input.층수 * 층고, 1),
        },
    });
});

app.Run();

// ── SVG 평면 미리보기 생성 ─────────────────────────────────────────────────────
static string BuildSvg(LawReviewInput inp, double 가로, double 세로, double 건축면적, double 층고)
{
    const double W = 400, H = 400, PAD = 48;
    var avail = W - PAD * 2;

    // 대지 사각형 (추정 정사각형)
    var 대지변 = Math.Sqrt(inp.대지면적);
    var siteScale = avail / 대지변;
    var 대지W = 대지변 * siteScale;
    var 대지H = 대지변 * siteScale;
    var sx = (W - 대지W) / 2;
    var sy = (H - 대지H) / 2 + 10;

    // 건물 박스
    var buildScale = avail / 대지변;
    var bw = 가로 * buildScale;
    var bh = 세로 * buildScale;
    var bx = sx + (대지W - bw) / 2;
    var by = sy + (대지H - bh) / 2;

    var 연면적 = 건축면적 * inp.층수;
    var 총높이  = inp.층수 * 층고;

    return $"""
        <svg xmlns="http://www.w3.org/2000/svg" width="400" height="400" viewBox="0 0 400 400" font-family="sans-serif">
          <!-- 배경 -->
          <rect width="400" height="400" fill="#f8fafc"/>
          <!-- 대지 경계 -->
          <rect x="{sx:F1}" y="{sy:F1}" width="{대지W:F1}" height="{대지H:F1}"
                fill="#fefce8" stroke="#a3a3a3" stroke-width="1.2" stroke-dasharray="5,3"/>
          <!-- 대지 면적 라벨 -->
          <text x="{sx + 4:F0}" y="{sy + 13:F0}" font-size="9" fill="#999">대지 {inp.대지면적:F0}㎡</text>
          <!-- 건물 매스 (배색: 저층 파랑 → 고층 하늘) -->
          <defs>
            <linearGradient id="massGrad" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stop-color="#60a5fa"/>
              <stop offset="100%" stop-color="#2563eb"/>
            </linearGradient>
          </defs>
          <rect x="{bx:F1}" y="{by:F1}" width="{bw:F1}" height="{bh:F1}"
                fill="url(#massGrad)" fill-opacity="0.45" stroke="#1d4ed8" stroke-width="2"/>
          <!-- 층 구분선 -->
          {string.Concat(Enumerable.Range(1, inp.층수 - 1).Select(i =>
          {
              var ly = by + bh * (1.0 - (double)i / inp.층수);
              return $"""<line x1="{bx:F1}" y1="{ly:F1}" x2="{bx + bw:F1}" y2="{ly:F1}" stroke="#3b82f6" stroke-width="0.6" stroke-opacity="0.5"/>""";
          }))}
          <!-- 층수 라벨 -->
          <text x="{bx + bw / 2:F0}" y="{by + bh / 2 + 5:F0}" text-anchor="middle" font-size="15" font-weight="bold" fill="#1e3a8a">{inp.층수}F</text>
          <!-- 상단 타이틀 -->
          <text x="200" y="22" text-anchor="middle" font-size="12" font-weight="bold" fill="#1e3a5f">{inp.용도}</text>
          <!-- 하단 스탯 -->
          <text x="200" y="{sy + 대지H + 18:F0}" text-anchor="middle" font-size="11" fill="#374151">
            건축면적 {건축면적:F0}㎡ · 연면적 {연면적:F0}㎡ · 총높이 {총높이:F1}m
          </text>
          <text x="200" y="{sy + 대지H + 33:F0}" text-anchor="middle" font-size="10" fill="#6b7280">
            건폐율 {inp.건폐율}% · 용적률 {inp.용적률}% · 층고 {층고:F1}m
          </text>
        </svg>
        """;
}

// ── DTO ───────────────────────────────────────────────────────────────────────
record LawReviewInput(
    double 대지면적,
    double 건폐율,
    double 용적률,
    int    층수,
    string 용도,
    double 최대연면적,
    double 대지가로 = 0,
    double 대지세로 = 0
);
