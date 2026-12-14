using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Xml;

namespace TalkTo
{
    [DataContract]
    internal sealed class Reply
    {
        [DataMember(Order = 1, IsRequired = true)] public string Id { get; set; }
        [DataMember(Order = 2, IsRequired = true)] public string Title { get; set; }
        [DataMember(Order = 3, IsRequired = true)] public string Body { get; set; }
        [DataMember(Order = 4)] public string Group { get; set; }
        [DataMember(Order = 5)] public string Code { get; set; }
        // Retain legacy icon choices when editing libraries created by 1.2.
        [DataMember(Order = 8, EmitDefaultValue = false)] public string Icon { get; set; }
        [DataMember(Order = 9)] public int Number { get; set; }
        internal string DisplayNumber { get { return Number.ToString("D2", CultureInfo.InvariantCulture); } }
        internal Reply WithNumber(int number)
        {
            if (number == Number) return this;
            var copy = (Reply)MemberwiseClone();
            copy.Number = number;
            return copy;
        }

        private DateTime lastUsed;

        [DataMember(Order = 7)]
        public DateTime LastUsed
        {
            get { return DateTime.SpecifyKind(lastUsed, DateTimeKind.Utc); }
            set { lastUsed = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value; }
        }

        public Reply()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = Body = Group = Code = String.Empty;
        }
    }

    internal static class Library
    {
        private static readonly ReplyStore Store = new ReplyStore(Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "Data", "replies.json"));

        internal static string FilePath { get { return Store.FilePath; } }
        internal static bool UsingExamples { get { return Store.UsingExamples; } }
        internal static List<Reply> Load() { return Store.Load(); }
        internal static void Save(List<Reply> items) { Store.Save(items); }
    }

    internal sealed class ReplyStore
    {
        internal string FilePath { get; private set; }
        internal bool UsingExamples { get; private set; }
        private string BackupPath { get { return FilePath + ".bak"; } }
        private readonly object gate = new object();
        private byte[] original;
        private bool loaded;
        private bool fromBackup;

        internal ReplyStore(string path)
        {
            if (!Path.IsPathRooted(path))
                throw new ArgumentException(Ui.Text("Укажите полный путь к библиотеке.",
                    "Enter the full path to the reply library."));
            FilePath = path;
        }

        private static DataContractJsonSerializer Serializer()
        {
            return new DataContractJsonSerializer(typeof(List<Reply>), new DataContractJsonSerializerSettings
            {
                DateTimeFormat = new DateTimeFormat("o", CultureInfo.InvariantCulture)
                {
                    DateTimeStyles = DateTimeStyles.RoundtripKind
                }
            });
        }

        private static byte[] ReadIfPresent(string path)
        {
            try { return File.ReadAllBytes(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        private static void Validate(List<Reply> items)
        {
            if (items == null)
                throw new InvalidDataException(Ui.Text("В файле нет списка шаблонов.",
                    "The file doesn't contain a list of replies."));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (Reply item in items)
            {
                if (item == null || String.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id))
                    throw new InvalidDataException(Ui.Text("У каждого шаблона должен быть свой идентификатор.",
                        "Each reply must have a unique ID."));
                if (String.IsNullOrWhiteSpace(item.Title) || String.IsNullOrWhiteSpace(item.Body))
                    throw new InvalidDataException(Ui.Text("Укажите название и текст шаблона.",
                        "Enter a title and message for each reply."));
            }
        }

        // Keep numbers independent of the visible row index. Old files get their
        // first numbers in list order and are only written on an explicit edit.
        private static void AssignNumbers(List<Reply> items)
        {
            var used = new HashSet<int>();
            int last = 0;
            foreach (Reply item in items)
            {
                if (item.Number > 0 && used.Add(item.Number)) last = Math.Max(last,item.Number);
                else item.Number = 0;
            }
            foreach (Reply item in items)
            {
                if (item.Number != 0) continue;
                do { last = last == Int32.MaxValue ? 1 : last+1; } while (!used.Add(last));
                item.Number = last;
            }
        }

        private static List<Reply> Decode(byte[] bytes)
        {
            List<Reply> items;
            try
            {
                using (var stream = new MemoryStream(bytes, false))
                    items = (List<Reply>)Serializer().ReadObject(stream);
            }
            catch (Exception ex)
            {
                if (!(ex is SerializationException || ex is XmlException || ex is FormatException
                    || ex is ArgumentException || ex is OverflowException)) throw;
                throw new InvalidDataException(Ui.Text("Не удалось прочитать файл шаблонов.",
                    "Couldn't read the reply library."), ex);
            }
            Validate(items);
            foreach (Reply item in items)
            {
                item.Code = item.Code ?? String.Empty;
                item.Group = item.Group ?? String.Empty;
            }
            return items;
        }

        internal List<Reply> Load()
        {
            lock (gate)
            {
                loaded = false;
                UsingExamples = false;
                original = ReadIfPresent(FilePath);
                fromBackup = false;
                List<Reply> items = null;
                if (original != null)
                {
                    try { items = Decode(original); }
                    catch (InvalidDataException) { fromBackup = true; }
                }
                if (items == null)
                {
                    byte[] copy = ReadIfPresent(BackupPath);
                    if (copy != null)
                    {
                        items = Decode(copy);
                        fromBackup = true;
                    }
                    else if (original != null)
                        throw new InvalidDataException(Ui.Text("Файл replies.json повреждён. Резервная копия не найдена.",
                            "The replies.json file is damaged. No backup was found."));
                    else
                    {
                        items = Examples();
                        UsingExamples = true;
                    }
                }
                if (!UsingExamples) AssignNumbers(items);
                loaded = true;
                return items;
            }
        }

        internal void Save(List<Reply> items)
        {
            lock (gate)
            {
                if (!loaded)
                    throw new InvalidOperationException(Ui.Text("Сначала откройте библиотеку шаблонов.",
                        "Open the reply library first."));
                Validate(items);
                AssignNumbers(items);
                string folder = Path.GetDirectoryName(FilePath);
                Directory.CreateDirectory(folder);
                string temp = Path.Combine(folder, Path.GetRandomFileName());
                bool pending = false;
                try
                {
                    using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        pending = true;
                        Serializer().WriteObject(stream, items);
                        stream.Flush(true);
                    }
                    byte[] next = File.ReadAllBytes(temp);
                    Decode(next);
                    byte[] current = ReadIfPresent(FilePath);
                    if (original == null ? current != null : current == null || !original.SequenceEqual(current))
                        throw new IOException(Ui.Text("Библиотека изменилась в другом окне. Откройте её заново.",
                            "The reply library changed in another window. Please reopen it."));

                    // При восстановлении не затираем рабочую копию повреждённым файлом.
                    if (current == null)
                        File.Move(temp, FilePath);
                    else
                        File.Replace(temp, FilePath, fromBackup
                            ? FilePath + ".damaged-" + Guid.NewGuid().ToString("N") : BackupPath);
                    pending = false;
                    original = next;
                    fromBackup = false;
                    UsingExamples = false;
                }
                finally
                {
                    if (pending)
                    {
                        try { File.Delete(temp); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            }
        }

        internal static List<Reply> Examples()
        {
            var items = Ui.Russian ? RussianExamples() : EnglishExamples();
            AssignNumbers(items);
            return items;
        }

        private static List<Reply> EnglishExamples()
        {
            return new List<Reply>
            {
                new Reply { Title = "Talk later", Group = "Personal",
                    Body = "I'm in a meeting. I'll text you when I'm free." },
                new Reply { Title = "Schedule a call", Group = "Work",
                    Body = "Does tomorrow at 3 PM work for a call?" },
                new Reply { Title = "Project details", Group = "Work",
                    Body = "Hi! Thanks for reaching out. I have three questions before I can estimate the cost and timeline.\r\n\r\n1. What do you need done?\r\n2. Can you share a few examples you like?\r\n3. When do you need it by?\r\n\r\nIf you have a project brief, please send me a link." },
                new Reply { Title = "Project files", Group = "Work",
                    Body = "Could you send me a link to the project folder and make sure I have access to the files?" },
                new Reply { Title = "See you tomorrow", Group = "Personal",
                    Body = "We're still on for tomorrow. See you then!" },
                new Reply { Title = "Feedback", Group = "Work",
                    Body = "What would you like to change? Please send all your feedback in one message so I don't miss anything." },
                new Reply { Title = "Timeline and payment", Group = "Work",
                    Body = "I'll send the first draft on Friday. You can pay half up front and the rest once you approve the final version." },
                new Reply { Title = "Project wrap-up", Group = "Work",
                    Body = "It was great working with you! Let me know if you need the source files in another format." },
                new Reply { Title = "Keep in touch", Group = "Personal",
                    Body = "If you have any questions, just let me know. Happy to help!" },
                new Reply { Title = "How are you?", Group = "Personal",
                    Body = "Hey! I'm doing well, thanks. How about you? What's new?" },
                new Reply { Title = "Running late", Group = "Personal",
                    Body = "Sorry, I'm running about 10 minutes late. I'll text you when I get there." },
                new Reply { Title = "On my way home", Group = "Family",
                    Body = "I'm on my way. I'll be home in about half an hour." },
                new Reply { Title = "Grocery run", Group = "Family",
                    Body = "I'm stopping at the store on my way home. What should I pick up for dinner?" },
                new Reply { Title = "Arrived safely", Group = "Family",
                    Body = "I made it here safely. Everything's fine. I'll call tonight." },
                new Reply { Title = "Sunday lunch", Group = "Family",
                    Body = "Let's have lunch at our place on Sunday at 2 PM. Who can make it?" }
            };
        }

        private static List<Reply> RussianExamples()
        {
            return new List<Reply>
            {
                new Reply { Title = "Отвечу позже", Group = "Личное",
                    Body = "Сейчас на встрече. Напишу, как освобожусь." },
                new Reply { Title = "Время созвона", Group = "Работа",
                    Body = "Давай созвонимся завтра в 15:00 по Москве. Тебе удобно?" },
                new Reply { Title = "Обсуждение проекта", Group = "Работа",
                    Body = "Привет! Спасибо за заявку. Чтобы оценить сроки и стоимость, уточню три вещи.\r\n\r\n1. Что нужно сделать?\r\n2. Есть ли примеры, которые тебе нравятся?\r\n3. К какой дате нужен результат?\r\n\r\nЕсли есть готовый бриф, пришли ссылку." },
                new Reply { Title = "Ссылка на материалы", Group = "Работа",
                    Body = "Пришли, пожалуйста, ссылку на папку с материалами. Проверь, что у меня есть доступ к файлам." },
                new Reply { Title = "Подтверждение встречи", Group = "Личное",
                    Body = "Всё в силе. До встречи завтра!" },
                new Reply { Title = "Обратная связь", Group = "Работа",
                    Body = "Какие изменения ты хотел бы внести? Собери, пожалуйста, все комментарии в одном сообщении, чтобы я ничего не упустил." },
                new Reply { Title = "Сроки и оплата", Group = "Работа",
                    Body = "Первый вариант пришлю в пятницу. Оплату можно разделить на две части. Половина до начала работы, остальное после согласования." },
                new Reply { Title = "Завершение проекта", Group = "Работа",
                    Body = "Спасибо за совместную работу! Было приятно делать этот проект. Если понадобятся исходники в другом формате, напиши." },
                new Reply { Title = "Остаёмся на связи", Group = "Личное",
                    Body = "Если возникнут вопросы, пиши. Буду рад помочь." },
                new Reply { Title = "Как дела?", Group = "Личное",
                    Body = "Привет! У меня всё хорошо, спасибо. А у тебя как дела? Что нового?" },
                new Reply { Title = "Немного задержусь", Group = "Личное",
                    Body = "Извини, задержусь минут на десять. Напишу, когда буду на месте." },
                new Reply { Title = "Еду домой", Group = "Семья",
                    Body = "Я уже в пути. Буду дома примерно через полчаса." },
                new Reply { Title = "Что купить?", Group = "Семья",
                    Body = "Зайду в магазин по дороге домой. Что купить к ужину?" },
                new Reply { Title = "Я на месте", Group = "Семья",
                    Body = "Я на месте, всё хорошо. Не переживайте, позвоню вечером." },
                new Reply { Title = "Воскресный обед", Group = "Семья",
                    Body = "Давайте соберёмся у нас в воскресенье в два часа. Кто сможет прийти?" }
            };
        }
    }
}
