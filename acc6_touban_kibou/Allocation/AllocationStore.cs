using System.Text.Json;

namespace acc6_touban_kibou.Allocation;

/// <summary>
/// 配分結果を App_Data/allocation/（年）_（期）.json に保存する（1 つの運転期につき最後の結果だけ。配分し直すと置き換える）。
/// 確定版ではなく案なので、確定版用の ShiftArchive テーブルには書かない。
/// </summary>
public class AllocationStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    private readonly string _dir;
    private readonly ILogger<AllocationStore> _logger;

    public AllocationStore(IWebHostEnvironment env, ILogger<AllocationStore> logger)
    {
        _dir = Path.Combine(env.ContentRootPath, "App_Data", "allocation");
        _logger = logger;
    }

    private string PathOf(int year, int no) => Path.Combine(_dir, $"{year}_{no}.json");

    public bool Exists(int year, int no) => File.Exists(PathOf(year, no));

    /// <summary>保存されている結果。なければ null（壊れていて読めないときも、ログに残して null）。</summary>
    public AllocationResult? Find(int year, int no)
    {
        var path = PathOf(year, no);
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<AllocationResult>(File.ReadAllText(path), Options);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "配分結果を読めませんでした（{Path}）", path);
            return null;
        }
    }

    // 書いている途中で止まっても前の結果が壊れないよう、別名で書いてから置き換える
    public void Save(AllocationResult result)
    {
        Directory.CreateDirectory(_dir);
        var path = PathOf(result.Year, result.No);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(result, Options));
        File.Move(temp, path, overwrite: true);
    }
}
