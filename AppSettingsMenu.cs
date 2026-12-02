namespace Win11Master;

public static class AppSettingsMenu
{
    public static void Run(bool isAdmin)
    {
        int sel = 0;
        while (true)
        {
            var cfg = AppConfig.Current;

            string themeName = cfg.Theme switch
            {
                AppTheme.Cyan => L.T("Бирюзовая (Cyan)", "Cyan (Default)"),
                AppTheme.Emerald => L.T("Изумрудная (Emerald)", "Emerald (Green)"),
                AppTheme.Amber => L.T("Янтарная (Amber)", "Amber (Gold)"),
                AppTheme.Purple => L.T("Фиолетовая (Purple)", "Purple (Neon)"),
                AppTheme.Crimson => L.T("Красная (Crimson)", "Crimson (Red)"),
                AppTheme.Monochrome => L.T("Монохром (White)", "Monochrome (White)"),
                _ => "Cyan"
            };

            string navName = cfg.Navigation == NavigationMode.Arrows
                ? L.T("Стрелки (↑/↓ + Enter)", "Arrow Keys (↑/↓ + Enter)")
                : L.T("Цифры (1, 2, 3...)", "Numbers (1, 2, 3...)");

            string langName = L.IsEnglish ? "English" : "Русский";

            var items = new List<(string Label, ConsoleColor Color)>
            {
                (L.T($"Тема оформления: {themeName}", $"App Theme: {themeName}"), UiHelpers.AccentColor),
                (L.T($"Режим навигации в меню: {navName}", $"Menu Navigation Mode: {navName}"), ConsoleColor.White),
                (L.T($"Язык интерфейса: {langName}", $"Interface Language: {langName}"), ConsoleColor.White),
                (L.T($"Подсказки клавиш внизу меню: {OnOff(cfg.ShowKeyHints)}", $"Show key hints at bottom: {OnOff(cfg.ShowKeyHints)}"), ConsoleColor.White),
                (L.T($"Автопроверка обновлений при запуске: {OnOff(cfg.AutoCheckAppUpdates)}", $"Auto-check updates on startup: {OnOff(cfg.AutoCheckAppUpdates)}"), ConsoleColor.White),
                (L.T("Сбросить настройки интерфейса по умолчанию", "Reset interface settings to default"), ConsoleColor.Yellow),
                (L.T("Назад в Мастер-меню", "Back to Master Menu"), ConsoleColor.DarkGray)
            };

            int choice = UiHelpers.ShowArrowMenu(
                L.T("НАСТРОЙКИ ПРИЛОЖЕНИЯ", "APP SETTINGS"),
                L.T("Тема, навигация и поведение", "Theme, Navigation & Behavior"),
                isAdmin,
                items,
                ref sel);

            if (choice == -1 || choice == items.Count - 1) return;

            switch (choice)
            {
                case 0:
                    int count = Enum.GetValues<AppTheme>().Length;
                    cfg.Theme = (AppTheme)(((int)cfg.Theme + 1) % count);
                    AppConfig.Save();
                    break;
                case 1:
                    cfg.Navigation = cfg.Navigation == NavigationMode.Arrows
                        ? NavigationMode.Numbers
                        : NavigationMode.Arrows;
                    AppConfig.Save();
                    break;
                case 2:
                    L.Toggle();
                    break;
                case 3:
                    cfg.ShowKeyHints = !cfg.ShowKeyHints;
                    AppConfig.Save();
                    break;
                case 4:
                    cfg.AutoCheckAppUpdates = !cfg.AutoCheckAppUpdates;
                    AppConfig.Save();
                    break;
                case 5:
                    cfg.Theme = AppTheme.Cyan;
                    cfg.Navigation = NavigationMode.Arrows;
                    cfg.ShowKeyHints = true;
                    cfg.AutoCheckAppUpdates = true;
                    AppConfig.Save();
                    break;
            }
        }
    }

    private static string OnOff(bool v) => v ? L.T("ВКЛ", "ON") : L.T("ВЫКЛ", "OFF");
}
