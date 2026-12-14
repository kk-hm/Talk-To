using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;

namespace TalkTo
{
    internal enum LanguageMode { Auto, Russian, English }

    internal static class Ui
    {
        internal static LanguageMode Mode { get; private set; }
        internal static bool Russian { get; private set; }

        static Ui() { Select(LanguageMode.Auto); }

        internal static bool Resolve(LanguageMode mode, CultureInfo windows)
        {
            return mode == LanguageMode.Russian ||
                   (mode == LanguageMode.Auto && windows.TwoLetterISOLanguageName == "ru");
        }

        internal static void Select(LanguageMode mode)
        {
            Mode = mode;
            Russian = Resolve(mode, CultureInfo.CurrentUICulture);
        }

        internal static string Text(string ru, string en) { return Russian ? ru : en; }

        internal static LanguageMode Read(string path)
        {
            try
            {
                string value = File.ReadAllText(path).Trim();
                if (value == "ru") return LanguageMode.Russian;
                if (value == "en") return LanguageMode.English;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return LanguageMode.Auto;
        }

        // Store only the language preference. Never save a reply or draft here.
        internal static void Save(string path, LanguageMode mode)
        {
            string value = mode == LanguageMode.Russian ? "ru" : mode == LanguageMode.English ? "en" : "auto";
            string folder = Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            string tmp = Path.Combine(folder, Path.GetRandomFileName());
            try
            {
                File.WriteAllText(tmp, value);
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            finally
            {
                try { File.Delete(tmp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal static void Apply(Window window)
        {
            window.Language = XmlLanguage.GetLanguage(Russian ? "ru-RU" : "en-US");
            var r = window.Resources;
            r["UiSearch"] = Text("Поиск по номеру, названию или тексту", "Search by number, title, or text");
            r["UiClear"] = Text("Очистить поиск", "Clear search");
            r["UiNew"] = Text("Новый шаблон", "New template");
            r["UiHide"] = Text("Скрыть", "Hide");
            r["UiBack"] = Text("Предыдущие категории", "Previous categories");
            r["UiMore"] = Text("Следующие категории", "Next categories");
            r["UiTemplates"] = Text("Шаблоны", "Templates");
            r["UiCopy"] = Text("Копировать", "Copy");
            r["UiEdit"] = Text("Изменить", "Edit");
            r["UiPaste"] = Text("Вставить", "Paste");
            r["UiTitle"] = Text("Название", "Title");
            r["UiGroup"] = Text("Категория", "Category");
            r["UiMessage"] = Text("Текст сообщения", "Message");
            r["UiSave"] = Text("Сохранить", "Save");
            r["UiCancel"] = Text("Отмена", "Cancel");
            r["UiDelete"] = Text("Удалить", "Delete");
        }
    }
}
