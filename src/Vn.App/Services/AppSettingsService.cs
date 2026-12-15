using System.Text;
using System.Text.Json;

namespace Vn.App.Services;

/// <summary>
/// 프로젝트 원본과 무관한 사용자별 편의 설정.
/// 읽기·쓰기에 실패해도 저작 작업 자체를 막지 않는다.
/// </summary>
internal static class AppSettingsService
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true
    };

    /// <summary>
    /// 테스트 격리의 손잡이 — <b>피해가 양방향이다.</b> 헤드리스
    /// MainWindow가 이 파일을 진짜 %APPDATA%에서 읽으면 개발자의 실제 최근 프로젝트를
    /// 열어 버리고(OnOpened — 그 프로젝트의 그날 상태에 따라 무관한 테스트들이 무작위로
    /// 죽고, 열자마자 실제 원고 폴더의 <c>exported/</c>에 진행 JSON을 쓴다), 반대로 테스트가 여는
    /// 임시 프로젝트가 <b>사용자의 진짜 최근 프로젝트를 덮어쓴다</b>.
    ///
    /// 돌려세우는 자리는 <c>Vn.App.Tests.TestProcessIsolation</c> 하나다(어셈블리가
    /// 실리는 순간 = 어떤 테스트보다 먼저). 주의: 경로를 바꾸는 것만으로는 모자란다 —
    /// 복원 자체를 끄는 <see cref="MainWindow.RestoreRecentProjectOnOpen"/>이 짝이다.
    /// 임시 경로가 비어 있어 복원이 <b>조용히 실패하는 것</b>에 기대면,
    /// 그 폴더에 프로젝트가 남을 때 같은 흔들림이 돌아온다.
    /// </summary>
    internal static string? SettingsPathOverride { get; set; }

    public static string SettingsPath => SettingsPathOverride ?? DefaultSettingsPath;

    private static readonly string DefaultSettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        AppIdentity.DataFolder,
        "settings.json");

    public static string? LoadRecentProject()
    {
        return LoadRecentProject(SettingsPath);
    }

    internal static string? LoadRecentProject(string settingsPath)
    {
        AppSettings settings = Load(settingsPath);
        string? path = settings.RecentProject;

        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return File.Exists(path) ? path : null;
        }
        catch (Exception exception) when (
            exception is ArgumentException or
                NotSupportedException or
                PathTooLongException or
                IOException or
                UnauthorizedAccessException)
        {
            // 설정에 남은 경로가 형식부터 깨져 있어도 앱은 계속 시작해야 한다.
            return null;
        }
    }

    public static void SaveRecentProject(string projectPath)
    {
        AppSettings settings = Load(SettingsPath);
        settings.RecentProject = NormalizeProjectKey(projectPath);
        Save(settings);
    }

    /// <summary>
    /// <b>하이어아키의 접힘</b> — 프로젝트별로.
    ///
    /// <b>왜 프로젝트 파일이 아닌가.</b> 프로젝트 파일은 <b>팀의 것</b>이고 커밋된다 —
    /// 내가 접어 둔 것이 남의 화면을 접으면 안 된다.
    ///
    /// 주의: <b>편 것과 접은 것을 둘 다</b> 싣는다. 트리는 <i>"고른 에피소드가 든 마디는 저절로
    /// 펴진다"</i>를 기본값으로 쓰므로, 접은 것만 기억하면 사람이 <b>일부러 편</b> 마디가
    /// 안 돌아오고, 편 것만 기억하면 <b>접은 것이 안 남는다</b>.
    /// </summary>
    public static (IReadOnlyList<string> Expanded, IReadOnlyList<string> Collapsed) LoadExplorerState(
        string projectPath) => LoadExplorerState(SettingsPath, projectPath);

    internal static (IReadOnlyList<string> Expanded, IReadOnlyList<string> Collapsed) LoadExplorerState(
        string settingsPath, string projectPath)
    {
        AppSettings settings = Load(settingsPath);
        ExplorerState? state = FindExplorer(settings, NormalizeProjectKey(projectPath));

        return (state?.Expanded ?? [], state?.Collapsed ?? []);
    }

    public static void SaveExplorerState(
        string projectPath, IEnumerable<string> expanded, IEnumerable<string> collapsed) =>
        SaveExplorerState(SettingsPath, projectPath, expanded, collapsed);

    internal static void SaveExplorerState(
        string settingsPath,
        string projectPath,
        IEnumerable<string> expanded,
        IEnumerable<string> collapsed)
    {
        AppSettings settings = Load(settingsPath);
        settings.Explorers ??= [];

        string key = NormalizeProjectKey(projectPath);

        // 대소문자만 다른 옛 열쇠가 있으면 그것을 쓴다 — 윈도에서 같은 프로젝트가 둘로 갈리면
        // 접힘이 경로를 어떻게 적었느냐에 따라 달라 보인다.
        key = settings.Explorers.Keys.FirstOrDefault(existing =>
            string.Equals(existing, key, StringComparison.OrdinalIgnoreCase)) ?? key;

        settings.Explorers[key] = new ExplorerState
        {
            Expanded = [.. expanded],
            Collapsed = [.. collapsed],
            HiddenChoices = settings.Explorers.TryGetValue(key, out ExplorerState? before) ? before.HiddenChoices : []
        };

        Prune(settings.Explorers);
        Save(settings, settingsPath);
    }

    /// <summary>
    /// [대본] 탭에서 빈 선택지 칸을 감춘 카드들 (인스펙터의 「빈 선택지 숨기기」) — 프로젝트별. 없는 카드는 칸이 셋 선다.
    /// 하이어아키 접힘과 같은 까닭으로 프로젝트 파일이 아니라 여기다(내 화면 편의가 팀의 파일을 바꾸면 안 된다).
    /// </summary>
    public static IReadOnlyList<string> LoadHiddenChoices(string projectPath) =>
        FindExplorer(Load(SettingsPath), NormalizeProjectKey(projectPath))?.HiddenChoices ?? [];

    public static void SaveHiddenChoices(string projectPath, IEnumerable<string> nodeIds)
    {
        AppSettings settings = Load(SettingsPath);
        settings.Explorers ??= [];

        string key = NormalizeProjectKey(projectPath);
        key = settings.Explorers.Keys.FirstOrDefault(existing =>
            string.Equals(existing, key, StringComparison.OrdinalIgnoreCase)) ?? key;

        ExplorerState state = settings.Explorers.TryGetValue(key, out ExplorerState? found) ? found : new ExplorerState();
        state.HiddenChoices = [.. nodeIds];
        settings.Explorers[key] = state;

        Prune(settings.Explorers);
        Save(settings);
    }

    /// <summary>격자 이동은 앱 설정에만 저장한다.</summary>
    public static bool LoadGridSnap() => Load(SettingsPath).GridSnap;

    public static void SaveGridSnap(bool value)
    {
        var settings = Load(SettingsPath);
        settings.GridSnap = value;
        Save(settings);
    }

    /// <summary>
    /// [구성] 탭 툴바의 「빈 선택지 숨기기」(앱 전체 하나). 하이어아키 접힘과 같은 까닭으로 프로젝트 파일이 아니라 여기다
    /// (내 화면 편의가 팀의 파일을 바꾸면 안 된다).
    /// </summary>
    public static bool LoadHideEmptyChoices() => Load(SettingsPath).HideEmptyChoices;

    public static void SaveHideEmptyChoices(bool hide)
    {
        AppSettings settings = Load(SettingsPath);
        settings.HideEmptyChoices = hide;
        Save(settings);
    }

    /// <summary>
    /// [구성] 탭 툴바의 「ID로 보기」(앱 전체 하나 — 처음에는 켜져 있다). 「빈 선택지 숨기기」와 같은 까닭으로 여기다(내 화면 편의).
    /// </summary>
    public static bool LoadShowIds() => Load(SettingsPath).ShowIds;

    public static void SaveShowIds(bool show)
    {
        AppSettings settings = Load(SettingsPath);
        settings.ShowIds = show;
        Save(settings);
    }

    /// <summary>[대본] 판의 미니맵을 보이는가 (설정 창 「기타」 — side-fold K3). 처음에는 보인다.</summary>
    public static bool LoadShowMinimap() => Load(SettingsPath).ShowMinimap;

    public static void SaveShowMinimap(bool show)
    {
        AppSettings settings = Load(SettingsPath);
        settings.ShowMinimap = show;
        Save(settings);
    }

    /// <summary>
    /// 판 위의 휠이 판을 옮기는가 (설정 창 「기타」의 「휠로 판 옮기기 (터치패드용)」 — writer-app WA3). 고른 적이 없으면 null이다 — 그때는 이 OS의 손을
    /// 따른다(<see cref="Views.BoardWheel.Pans"/>).
    /// </summary>
    public static bool? LoadWheelPansBoard() => Load(SettingsPath).WheelPansBoard;

    public static void SaveWheelPansBoard(bool? pans)
    {
        AppSettings settings = Load(SettingsPath);
        settings.WheelPansBoard = pans;
        Save(settings);
    }

    /// <summary>[대본] 카드 글 칸 위의 휠이 (글이 칸보다 길면) 글을 스크롤하는가 — 설정 창 「기타」(2026-12-04 소유자). 처음에는 꺼져 있다(판 배율 · 옮기기).</summary>
    public static bool LoadWritingBoxWheelScrolls() => Load(SettingsPath).WritingBoxWheelScrolls;

    public static void SaveWritingBoxWheelScrolls(bool scrolls)
    {
        AppSettings settings = Load(SettingsPath);
        settings.WritingBoxWheelScrolls = scrolls;
        Save(settings);
    }

    /// <summary>[대본] 판의 이름표에 「챕터」 · 「장면」 낱말을 붙이는가 — 설정 창 「기타」(2026-12-04 소유자). 처음에는 붙인다.</summary>
    public static bool LoadFrameLabelKindWords() => Load(SettingsPath).FrameLabelKindWords;

    public static void SaveFrameLabelKindWords(bool shown)
    {
        AppSettings settings = Load(SettingsPath);
        settings.FrameLabelKindWords = shown;
        Save(settings);
    }

    /// <summary>[대본] 판에 새로 잇는 선의 꼴(설정 창 「기타」의 「선택지 선」 · <see cref="Views.BoardLines"/>) — 「curve」 · 「straight」, null이면 직각.</summary>
    public static string? LoadNewLineShape() => Load(SettingsPath).NewLineShape;

    public static void SaveNewLineShape(string? shape)
    {
        AppSettings settings = Load(SettingsPath);
        settings.NewLineShape = shape;
        Save(settings);
    }

    /// <summary>
    /// 툴 화면의 언어 (설정 창 「기타」의 언어 칸 — english-ui E1 · <see cref="UiLanguage"/>) — 「ko」 · 「en」, null이면 PC 언어를 따른다.
    /// 다시 켤 때 반영한다.
    /// </summary>
    public static string? LoadLanguage() => UiLanguage.Normalize(Load(SettingsPath).Language);

    public static void SaveLanguage(string? language)
    {
        AppSettings settings = Load(SettingsPath);
        settings.Language = UiLanguage.Normalize(language);
        Save(settings);
    }

    /// <summary>
    /// 툴의 테마 (설정 창 「기타」의 테마 칸 — themes · <see cref="Theming.ThemeCatalog"/>) — 테마의 이름(「clear-sky」 · 「classic」), null이면
    /// 처음 테마(<see cref="Theming.ThemeCatalog.Default"/>). 다시 켤 때 반영한다.
    /// </summary>
    public static string? LoadTheme() => Theming.ThemeCatalog.Normalize(Load(SettingsPath).Theme);

    public static void SaveTheme(string? theme)
    {
        AppSettings settings = Load(SettingsPath);
        settings.Theme = Theming.ThemeCatalog.Normalize(theme);
        Save(settings);
    }

    /// <summary>설명을 간소화하는가 (설정 창 「기타」 — brief-guides G1). 처음에는 다 보인다.</summary>
    public static bool LoadBriefGuides() => Load(SettingsPath).BriefGuides;

    public static void SaveBriefGuides(bool brief)
    {
        AppSettings settings = Load(SettingsPath);
        settings.BriefGuides = brief;
        Save(settings);
    }

    /// <summary>[대본] 판 카드 글 칸의 글꼴 · 글자 크기 · 줄 간격(%) (설정 창 「대본 글 칸」 — writer-comfort WC5). 글꼴이 비면 기본 글꼴이다.</summary>
    public static (string Family, double Size, int LineSpacing) LoadScriptFont()
    {
        AppSettings settings = Load(SettingsPath);
        return (settings.ScriptFontFamily ?? string.Empty, settings.ScriptFontSize, settings.ScriptLineSpacing);
    }

    public static void SaveScriptFont(string family, double size, int lineSpacing)
    {
        AppSettings settings = Load(SettingsPath);
        settings.ScriptFontFamily = family.Length == 0 ? null : family;
        settings.ScriptFontSize = size;
        settings.ScriptLineSpacing = lineSpacing;
        Save(settings);
    }

    /// <summary>새 카드 글의 굵게 · 기본 글자색(설정 창 「대본 글 칸」 — writer-formatting WF-D16). 글자색이 없으면 테마의 것.</summary>
    public static (bool Bold, string? Color) LoadScriptLook()
    {
        AppSettings settings = Load(SettingsPath);
        return (settings.ScriptFontBold, settings.ScriptFontColor);
    }

    public static void SaveScriptLook(bool bold, string? color)
    {
        AppSettings settings = Load(SettingsPath);
        settings.ScriptFontBold = bold;
        settings.ScriptFontColor = color;
        Save(settings);
    }

    /// <summary>[대본] 판 새 카드의 크기와 「글 맞춤이 기본 크기를 지킨다」(설정 창 「[대본] 새 카드」 — 2026-11-25).</summary>
    public static (double Width, double WritingHeight, bool FitKeeps) LoadNewCardSize()
    {
        AppSettings settings = Load(SettingsPath);
        return (settings.NewCardWidth, settings.NewCardWritingHeight, settings.FitKeepsNewCardSize);
    }

    public static void SaveNewCardSize(double width, double writingHeight, bool fitKeeps)
    {
        AppSettings settings = Load(SettingsPath);
        settings.NewCardWidth = width;
        settings.NewCardWritingHeight = writingHeight;
        settings.FitKeepsNewCardSize = fitKeeps;
        Save(settings);
    }

    /// <summary>
    /// 기본 크기로 고정할 쪽 — 가로 고정 · 세로 고정(설정 「[대본] 카드 기본 크기」 · 2026-12-14 소유자 — 「가로, 세로 개별로 체크박스를 둔 뒤에」). 고른 쪽은 카드의
    /// [기본 크기로 고정] 단추가 묶고, 새 카드도 그쪽을 고정한 채로 선다. 처음(두 칸이 없는 설정 파일)에는 옛 칸 「가로만 고정한다」(PinWidthOnly · 2026-11-26)를
    /// 옮긴다 — 켜져 있었으면 가로만, 꺼져 있었으면 가로 · 세로 모두. 옛 칸도 없으면 둘 다 꺼짐이다.
    /// </summary>
    public static (bool Width, bool Height) LoadPinAxes() => PinAxesOf(Load(SettingsPath));

    /// <summary>설정 한 벌에서 고정할 쪽을 읽는다 — 새 두 칸이 있으면 그것, 없으면 옛 칸을 옮긴다(<see cref="LoadPinAxes"/>).</summary>
    internal static (bool Width, bool Height) PinAxesOf(AppSettings settings)
    {
        if (settings.PinBaseWidth is not null || settings.PinBaseHeight is not null)
        {
            return (settings.PinBaseWidth == true, settings.PinBaseHeight == true);
        }

        return settings.PinWidthOnly switch
        {
            true => (true, false),
            false => (true, true),
            null => (false, false)
        };
    }

    public static void SavePinAxes(bool width, bool height)
    {
        AppSettings settings = Load(SettingsPath);
        settings.PinBaseWidth = width;
        settings.PinBaseHeight = height;
        settings.PinWidthOnly = null;   // 옛 칸은 옮겼다 — 남겨 두면 두 칸을 지운 설정 파일이 옛 뜻으로 돌아간다
        Save(settings);
    }

    /// <summary>하이어아키 기둥을 접어 두었는가 (두 그래프가 함께 쓴다).</summary>
    public static bool LoadHierarchyFolded() => Load(SettingsPath).HierarchyFolded;

    public static void SaveHierarchyFolded(bool folded)
    {
        AppSettings settings = Load(SettingsPath);
        settings.HierarchyFolded = folded;
        Save(settings);
    }

    /// <summary>오른쪽 기둥(탭 셋)을 접어 두었는가 (두 그래프가 함께 쓴다 — side-fold K1).</summary>
    public static bool LoadSideFolded() => Load(SettingsPath).SideFolded;

    public static void SaveSideFolded(bool folded)
    {
        AppSettings settings = Load(SettingsPath);
        settings.SideFolded = folded;
        Save(settings);
    }

    private static ExplorerState? FindExplorer(AppSettings settings, string key) =>
        settings.Explorers?.FirstOrDefault(entry =>
            string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>
    /// 사라진 프로젝트의 접힘을 버린다 — 설정 파일이 <b>자라기만</b> 하면 안 된다.
    ///
    /// 주의: <b>못 읽는 경로는 남긴다.</b> 없는 것과 못 읽는 것은 다르다 — 네트워크 드라이브가
    /// 잠깐 안 붙었다고 그 프로젝트의 접힘을 버리면 돌아왔을 때 트리가 통째로 펴져 있다.
    /// </summary>
    private static void Prune(Dictionary<string, ExplorerState> explorers)
    {
        foreach (string key in explorers.Keys.ToList())
        {
            try
            {
                if (!File.Exists(key))
                {
                    explorers.Remove(key);
                }
            }
            catch (Exception exception) when (
                exception is ArgumentException or
                    NotSupportedException or
                    PathTooLongException or
                    IOException or
                    UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// 설정 파일이 없거나, 잘린 JSON이거나, 형이 전혀 다른 내용이어도 기본값으로 돌아간다.
    /// 편의 설정 하나 때문에 앱이 시작하지 못하는 일은 없어야 한다.
    /// </summary>
    internal static AppSettings Load(string settingsPath)
    {
        try
        {
            if (!File.Exists(settingsPath))
            {
                return new AppSettings();
            }

            return JsonSerializer.Deserialize<AppSettings>(
                       File.ReadAllText(settingsPath),
                       ReadOptions)
                   ?? new AppSettings();
        }
        catch (Exception exception) when (
            exception is IOException or
                UnauthorizedAccessException or
                JsonException or
                NotSupportedException or
                ArgumentException)
        {
            return new AppSettings();
        }
    }

    private static void Save(AppSettings settings) => Save(settings, SettingsPath);

    private static void Save(AppSettings settings, string settingsPath)
    {
        try
        {
            string? directory = Path.GetDirectoryName(settingsPath);

            if (directory is not null)
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(
                settingsPath,
                JsonSerializer.Serialize(settings, WriteOptions),
                new UTF8Encoding(false));
        }
        catch (Exception exception) when (
            exception is IOException or
                UnauthorizedAccessException or
                NotSupportedException or
                ArgumentException)
        {
            // 편의 설정을 기억하지 못해도 프로젝트와 원고는 계속 사용할 수 있다.
        }
    }

    private static string NormalizeProjectKey(string projectPath)
    {
        try
        {
            return Path.GetFullPath(projectPath);
        }
        catch (Exception exception) when (
            exception is ArgumentException or NotSupportedException)
        {
            return projectPath;
        }
    }

    internal sealed class AppSettings
    {
        public string? RecentProject { get; set; }

        /// <summary>프로젝트 경로 → 하이어아키 접힘. null이면 기억한 것이 없다.</summary>
        public Dictionary<string, ExplorerState>? Explorers { get; set; }

        /// <summary>하이어아키 기둥을 접어 두었는가 — 프로젝트와 상관없는 화면 편의라 하나만 둔다.</summary>
        public bool HierarchyFolded { get; set; }

        /// <summary>오른쪽 기둥(인스펙터 · 화자 · 조건 및 스탯)을 접어 두었는가 — <see cref="LoadSideFolded"/>.</summary>
        public bool SideFolded { get; set; }

        /// <summary>[구성] 탭의 「빈 선택지 숨기기」 — <see cref="LoadHideEmptyChoices"/>.</summary>
        public bool HideEmptyChoices { get; set; }
        public bool GridSnap { get; set; }

        /// <summary>[구성] 탭의 「ID로 보기」 — <see cref="LoadShowIds"/>. 처음(이 칸이 없는 설정 파일)에는 켜져 있다.</summary>
        public bool ShowIds { get; set; } = true;

        /// <summary>[대본] 판의 미니맵 — <see cref="LoadShowMinimap"/>. 처음(이 칸이 없는 설정 파일)에는 보인다.</summary>
        public bool ShowMinimap { get; set; } = true;

        /// <summary>설명 간소화 — <see cref="LoadBriefGuides"/>. 처음에는 꺼져 있다(안내가 다 보인다).</summary>
        public bool BriefGuides { get; set; }

        /// <summary>판 위의 휠이 판을 옮기는가 — <see cref="LoadWheelPansBoard"/>. null이면 고른 적이 없다(이 OS의 손을 따른다).</summary>
        public bool? WheelPansBoard { get; set; }

        /// <summary>카드 글 칸 위의 휠이 글을 스크롤하는가 — <see cref="LoadWritingBoxWheelScrolls"/>. 처음에는 꺼져 있다.</summary>
        public bool WritingBoxWheelScrolls { get; set; }

        /// <summary>판의 이름표에 「챕터」 · 「장면」 낱말을 붙이는가 — <see cref="LoadFrameLabelKindWords"/>. 처음에는 붙인다.</summary>
        public bool FrameLabelKindWords { get; set; } = true;

        /// <summary>[대본] 판에 새로 잇는 선의 꼴 — <see cref="LoadNewLineShape"/>. null이면 직각.</summary>
        public string? NewLineShape { get; set; }

        /// <summary>[대본] 카드 글 칸의 글꼴 이름 — <see cref="LoadScriptFont"/>. null이면 기본 글꼴.</summary>
        public string? ScriptFontFamily { get; set; }

        /// <summary>[대본] 카드 글 칸의 글자 크기 — 처음에는 11.</summary>
        public double ScriptFontSize { get; set; } = Views.ScriptFont.DefaultSize;

        /// <summary>[대본] 카드 글 칸의 줄 간격 — 글자 크기에 대한 %, 처음에는 140.</summary>
        public int ScriptLineSpacing { get; set; } = Views.ScriptFont.DefaultLineSpacing;

        /// <summary>새 카드 글을 굵게 — <see cref="LoadScriptLook"/>.</summary>
        public bool ScriptFontBold { get; set; }

        /// <summary>새 카드 글의 기본 글자색(<c>#RRGGBB</c>) — null이면 테마의 글자색.</summary>
        public string? ScriptFontColor { get; set; }

        /// <summary>[대본] 새 카드의 폭 — <see cref="LoadNewCardSize"/>. 처음에는 480.</summary>
        public double NewCardWidth { get; set; } = Views.CardDefaults.DefaultWidth;

        /// <summary>[대본] 새 카드의 글 칸 높이 — 처음에는 160.</summary>
        public double NewCardWritingHeight { get; set; } = Views.CardDefaults.DefaultWritingHeight;

        /// <summary>글 맞춤이 새 카드 크기보다 작게 줄이지 않는가 — 처음(이 칸이 없는 설정 파일)에는 켜져 있다.</summary>
        public bool FitKeepsNewCardSize { get; set; } = true;

        /// <summary>
        /// ⛔ 옛 칸 — 기본 크기로 고정할 때 가로만 고정하는가(2026-11-26 ~ 2026-12-14). <see cref="LoadPinAxes"/>가 새 두 칸이 없을 때만 옮겨 읽고, 새 두 칸을
        /// 적으면 지운다.
        /// </summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? PinWidthOnly { get; set; }

        /// <summary>기본 크기로 가로를 고정하는가 — <see cref="LoadPinAxes"/>. null이면 아직 적지 않았다.</summary>
        public bool? PinBaseWidth { get; set; }

        /// <summary>기본 크기로 세로(글 칸 높이)를 고정하는가 — <see cref="LoadPinAxes"/>. null이면 아직 적지 않았다.</summary>
        public bool? PinBaseHeight { get; set; }

        /// <summary>툴 화면의 언어 — <see cref="LoadLanguage"/>. null이면 PC 언어를 따른다.</summary>
        public string? Language { get; set; }

        /// <summary>툴의 테마 — <see cref="LoadTheme"/>. null이면 처음 테마.</summary>
        public string? Theme { get; set; }
    }

    /// <summary>
    /// 한 프로젝트의 화면 기억 — 하이어아키 접힘(마디 <b>열쇠</b>만 싣는다 — 트리 구조는 그릴 때마다 프로젝트에서 다시 나오므로,
    /// 여기 남은 것이 실제 마디와 안 맞으면 그냥 안 쓰인다)과 [대본] 탭에서 빈 선택지 칸을 감춘 카드들.
    /// </summary>
    internal sealed class ExplorerState
    {
        public List<string> Expanded { get; set; } = [];

        public List<string> Collapsed { get; set; } = [];

        /// <summary>빈 선택지 칸을 감춘 카드(노드 Id) — [대본] 탭 인스펙터의 「빈 선택지 숨기기」.</summary>
        public List<string> HiddenChoices { get; set; } = [];
    }
}
