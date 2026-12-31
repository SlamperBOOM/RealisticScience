using System.Collections.Generic;
using KSP.Localization;

namespace RealisticScience
{
    // Only translate presentation text. Config tokens and save IDs remain invariant.
    internal static class Loc
    {
        public static bool Ru => Localizer.CurrentLanguage == "ru";
        public static string T(string english) =>
            Ru && Russian.TryGetValue(english, out var value) ? value : english;

        public static string Terms(string list)
        {
            if (string.IsNullOrEmpty(list)) return string.Empty;
            var items = list.Split(',');
            for (int i = 0; i < items.Length; i++)
            {
                var pair = items[i].Trim().Split(':');
                items[i] = Term(pair[0]) + (pair.Length > 1 ? ": " + pair[1] : "");
            }
            return string.Join(", ", items);
        }

        public static string Term(string token)
        {
            switch (token)
            {
                case "True": return Ru ? "любой член экипажа" : "any crew";
                case "Scientist": return Ru ? "учёный" : "scientist";
                case "Pilot": return Ru ? "пилот" : "pilot";
                case "Engineer": return Ru ? "инженер" : "engineer";
                case "CrewMin": return Ru ? "Мин. экипаж" : "Minimum crew";
                case "Sunlight": return Ru ? "Солнечный свет" : "Sunlight";
                case "Shadow": return Ru ? "Тень" : "Shadow";
                case "Greenhouse": return Ru ? "Теплица" : "Greenhouse";
                case "HomeBody": return Ru ? "Родная планета" : "Home world";
                case "HomeBodyAndMoons": return Ru ? "Родная планета и её спутники" : "Home world and its moons";
                case "Suns": return Ru ? "Звёзды" : "Stars";
                case "Planets": return Ru ? "Планеты" : "Planets";
                case "Moons": return Ru ? "Спутники" : "Moons";
                case "AltitudeMin": return Ru ? "Мин. высота (м)" : "Min. altitude (m)";
                case "AltitudeMax": return Ru ? "Макс. высота (м)" : "Max. altitude (m)";
                case "OrbitMinInclination": return Ru ? "Мин. наклонение" : "Min. inclination";
                case "OrbitMaxInclination": return Ru ? "Макс. наклонение" : "Max. inclination";
                case "OrbitMinEccentricity": return Ru ? "Мин. эксцентриситет" : "Min. eccentricity";
                case "OrbitMaxEccentricity": return Ru ? "Макс. эксцентриситет" : "Max. eccentricity";
                case "AdministrationLevelMin": return Ru ? "Администрация, ур." : "Administration level";
                case "AstronautComplexLevelMin": return Ru ? "Центр подготовки, ур." : "Astronaut Complex level";
                case "TrackingStationLevelMin": return Ru ? "Станция слежения, ур." : "Tracking Station level";
                case "MissionControlLevelMin": return Ru ? "ЦУП, ур." : "Mission Control level";
                case "PRELAUNCH": return Ru ? "Перед стартом" : "Prelaunch";
                case "LANDED": return Ru ? "На поверхности" : "Landed";
                case "SPLASHED": return Ru ? "На воде" : "Splashed";
                case "FLYING": return Ru ? "В полёте" : "In flight";
                case "SUB_ORBITAL": return Ru ? "Суборбитальный полёт" : "Suborbital";
                case "ORBITING": return Ru ? "На орбите" : "In orbit";
                case "ESCAPING": return Ru ? "Уход с орбиты" : "Escaping";
                case "DOCKED": return Ru ? "Стыковка" : "Docked";
                case "SrfLanded": return Ru ? "На поверхности" : "Landed";
                case "SrfSplashed": return Ru ? "На воде" : "Splashed";
                case "FlyingLow": return Ru ? "Низкий полёт" : "Flying low";
                case "FlyingHigh": return Ru ? "Высокий полёт" : "Flying high";
                case "InSpaceLow": return Ru ? "Ближний космос" : "Low space";
                case "InSpaceHigh": return Ru ? "Дальний космос" : "High space";
                case "Ore": return Ru ? "Руда" : "Ore";
                default: return token;
            }
        }

        static readonly Dictionary<string, string> Russian = new Dictionary<string, string>
        {
            { "   (* = per biome)", "   (* зависит от биома)" },
            { "Sample for lab analysis", "Образец для анализа в лаборатории" },
            { "Data", "Данные" },
            { "Files", "Файлы" },
            { "Samples", "Образцы" },
            { "Queued: ", "В очереди: " },
            { "Delete", "Удалить" },
            { "Confirm delete", "Да, удалить" },
            { "Delete permanently?", "Удалить безвозвратно?" },
            { "Waiting to send", "Ожидание передачи" },
            { "Waiting for lab", "Ожидание анализа" },
            { "No other storage on board.", "На корабле нет других хранилищ." },
            { "No space", "Нет места" },
            { "Partial transfer: ", "Поместится только часть: " },
            { "Free: ", "Свободно: " },
            { "Merge samples", "Объединить образцы" },
            { "Free slots: ", "Свободных мест: " },
            { "Analysis rate", "Скорость анализа" },
            { "Queued", "В очереди" },
            { "Queue ETA", "До конца очереди" },
            { "Paused", "Пауза" },
            { "In progress", "В работе" },
            { "Not selected", "Не выбран" },
            { "Scientists: ", "Учёных: " },
            { "Times include earlier samples. Send completed files from Storage.", "Время рассчитано с учётом очереди. Готовые файлы можно передать из «Хранилища»." },
            { "Attention", "Внимание" },
            { "To send", "К отправке" },
            { "All", "Все" },
            { "Group by body", "По небесным телам" },
            { "Vessel or body", "Корабль или тело" },
            { "No matches. Change the filter or search.", "Ничего не найдено. Измените фильтр или запрос." },
            { "Completed", "Завершено" },
            { "Storage full", "Хранилище заполнено" },
            { "Reset needed", "Перезарядить" },
            { "Import from containers", "Импорт из контейнеров" },
            { "Enabled", "Включено" },
            { "Collecting data", "Идёт сбор данных" },
            { "   ETA ", "   Осталось " },
            { "   to go ", "   До конца " },
            { "  <color=#9a9a9a>(with the technologies researched now)</color>", "  <color=#9a9a9a>(с учётом изученных технологий)</color>" },
            { " (or a working laboratory)", " или работающая лаборатория" },
            { " (or a working laboratory).</color>", " или работающая лаборатория.</color>" },
            { " (sample, needs a laboratory)", " (образец для лаборатории)" },
            { " (scientist bonus)", " (бонус учёных)" },
            { " EC/s", " ед. заряда/с" },
            { " and ", " и " },
            { " done", " готово" },
            { " experiments installed (", " экспериментов (типов: " },
            { " file(s), ", " файл., " },
            { " free)", " свободно)" },
            { " funds", " средств" },
            { " kg, +", " кг, +" },
            { " kinds), ", "), лабораторий: " },
            { " laboratories", "" },
            { " left", " осталось" },
            { " need a reset</color>   ", " требуют перезарядки</color>   " },
            { " not ", " кроме " },
            { " of ", " из " },
            { " of work", " работы" },
            { " or a working laboratory needed to reset", " или работающая лаборатория для перезарядки" },
            { " queued, ETA ", " в очереди, осталось " },
            { " results", " рез." },
            { " running", " в работе" },
            { " sample slots", " мест для образцов" },
            { " sample(s)", " обр." },
            { " samples", " обр." },
            { " sci", " очк." },
            { " science, ", " очк. науки, " },
            { " slots", " слотов" },
            { " stock results in containers (import them in the Storage tab)</color>", " штатных результатов в контейнерах. Импортируйте их во вкладке «Хранилище».</color>" },
            { " to recover)", " на подготовку)" },
            { " to send", " к отправке" },
            { " whole", " полн." },
            { " working", " в работе" },
            { "); works in: ", "); условия: " },
            { ", crew: ", ", экипаж: " },
            { ", needs a scientist", ", нужен учёный" },
            { ", no scientist in this part", ", в модуле нет учёного" },
            { ", recovering for ", ", подготовка займёт " },
            { ", sample", ", образец" },
            { ", scientists in this part: ", ", учёных в модуле: " },
            { ", total ", ", всего " },
            { ". What each installed experiment can do right here.</color>", ". Доступность экспериментов в текущих условиях.</color>" },
            { "/s", "/с" },
            { ": reset", ": перезаряжено" },
            { "; not ", "; кроме " },
            { "; only ", "; только " },
            { "<1s", "<1 с" },
            { "<b>None</b>   (saves mass and cost)", "<b>Пусто</b>   (меньше масса и стоимость)" },
            { "<color=#80d060>can run here</color>", "<color=#80d060>доступно</color>" },
            { "<color=#9a9a9a>Analysed samples become data files, which are then sent from the Storage tab. ", "<color=#9a9a9a>После анализа образцы превращаются в файлы. Их можно отправить из вкладки «Хранилище». " },
            { "<color=#9a9a9a>At ", "<color=#9a9a9a>Место: " },
            { "<color=#9a9a9a>Collected the stock way. Import puts them into this vessel's storage, ", "<color=#9a9a9a>Импорт перенесёт результаты в хранилище корабля. " },
            { "<color=#9a9a9a>Laboratory: ", "<color=#9a9a9a>Лаборатория: " },
            { "<color=#9a9a9a>done here</color>", "<color=#9a9a9a>завершено</color>" },
            { "<color=#9a9a9a>whole subject: ", "<color=#9a9a9a>Полный цикл: " },
            { "<color=#ffb030>A laboratory with power and a scientist aboard is needed to reconfigure in flight.</color>", "Для смены эксперимента в полёте нужна работающая лаборатория с питанием и учёным на борту." },
            { "<color=#ffb030>Needs a running laboratory with power and a scientist aboard.</color>", "<color=#ffb030>Нужна работающая лаборатория с питанием и учёным на борту.</color>" },
            { "<color=#ffb030>Supplies used up: needs a reset by ", "<color=#ffb030>Материалы кончились. Для перезарядки нужен " },
            { "<color=#ffb030>blocked</color>", "<color=#ffb030>недоступно</color>" },
            { "<color=#ffb030>nothing chosen</color>", "<color=#ffb030>ничего не выбрано</color>" },
            { "<color=#ffb030>sample</color>", "<color=#ffb030>образец</color>" },
            { "<i>no files</i>", "<i>Файлов нет</i>" },
            { "<i>no samples on board</i>", "<i>На борту нет образцов</i>" },
            { "<i>no samples</i>", "<i>Образцов нет</i>" },
            { "A laboratory works on samples stored anywhere on the vessel.</color>", "Лаборатория работает с образцами из всех отсеков корабля.</color>" },
            { "Analyse", "Анализ" },
            { "Analysis complete: ", "Анализ завершён: " },
            { "Auto-send new files", "Автопередача новых файлов" },
            { "Body", "Небесное тело" },
            { "Cancel", "Отмена" },
            { "Change...", "Изменить…" },
            { "Clear", "Очистить" },
            { "Clear ", "Очистить " },
            { "Crew", "Экипаж" },
            { "Data   ", "Данные   " },
            { "Data size", "Объём данных" },
            { "Data storage", "Хранилище данных" },
            { "Duration", "Длительность" },
            { "ETA ", "Осталось " },
            { "EVA: a kerbal has to leave the vessel", "ВКД: требуется выход из корабля" },
            { "Electric charge", "Электричество" },
            { "Everything is collected for this subject.", "Все данные по этой теме собраны." },
            { "Experiment setups: +", "Оборудование: +" },
            { "Types: ", "видов: " },
            { "Sample slots", "Места для проб" },
            { "Experiments", "Эксперименты" },
            { "Flying high", "Высокий полёт" },
            { "Flying low", "Низкий полёт" },
            { "Hold all", "Приостановить всё" },
            { "Import", "Импорт" },
            { "Import all", "Импортировать всё" },
            { "In space high", "Дальний космос" },
            { "In space low", "Ближний космос" },
            { "Info: ", "Сведения: " },
            { "Laboratories", "Лаборатории" },
            { "Laboratory", "Лаборатория" },
            { "Landed", "На поверхности" },
            { "Left: ", "Осталось: " },
            { "Link: ", "Связь: " },
            { "Move", "Перенести" },
            { "Move to:", "Перенести в:" },
            { "No data storage on this vessel.", "На корабле нет хранилища данных." },
            { "No experiments installed.", "На корабле нет экспериментов." },
            { "No experiments installed. Choose them in the VAB: part menu, \"Experiments\".", "Нет экспериментов. Выберите их в редакторе через меню детали «Эксперименты»." },
            { "No laboratory on this vessel (a part with the stock science lab module is needed).", "На корабле нет лаборатории. Добавьте деталь со штатным модулем научной лаборатории." },
            { "No science equipment on this ship yet.", "На корабле пока нет научного оборудования." },
            { "No vessels with science equipment.", "Нет кораблей с научным оборудованием." },
            { "Part mass / cost", "Масса / цена" },
            { "Planner", "Планирование" },
            { "RealisticScience  <color=#c0c0c0>ship science</color>", "RealisticScience  <color=#c0c0c0>научное оборудование</color>" },
            { "Reconfigure", "Смена экспериментов" },
            { "Requires", "Требования" },
            { "Reset", "Перезарядить" },
            { "Reset: ", "Перезарядка: " },
            { "Resources in total", "Расход за цикл" },
            { "Ready to start", "Можно запустить" },
            { "Ready only", "Только доступные" },
            { "Unavailable", "Недоступны" },
            { "No experiments ready.", "Нет доступных экспериментов." },
            { "Running", "В работе" },
            { "Samples   ", "Образцы   " },
            { "Samples to analyse", "Образцы для анализа" },
            { "Science value", "Научная ценность" },
            { "Select", "Выбрать" },
            { "Empty slot", "Свободно" },
            { "Selected", "Выбрано" },
            { "Send", "Отправить" },
            { "Send all", "Отправить всё" },
            { "Situations", "Условия" },
            { "Slot ", "Слот " },
            { "Splashed", "На воде" },
            { "Start", "Запуск" },
            { "Start all", "Запустить все" },
            { "Stock containers   ", "Штатные контейнеры   " },
            { "Stop", "Стоп" },
            { "Stop all", "Остановить все" },
            { "Storage", "Хранилище" },
            { "Storage: ", "Хранилище: " },
            { "Summary", "Сводка" },
            { "Supplies", "Материалы" },
            { "Supplies: ", "Материалы: " },
            { "Vessels", "Корабли" },
            { "\nCrew: ", "\nЭкипаж: " },
            { "\nRequires a Scientist", "\nТребуется учёный" },
            { "\nRequires: ", "\nТребования: " },
            { "\nResources in total: ", "\nРасход за цикл: " },
            { "\nSample: must be analysed in a laboratory", "\nОбразец: требуется анализ в лаборатории" },
            { "a greenhouse on board", "теплица на борту" },
            { "analysing", "идёт анализ" },
            { "any", "любые" },
            { "any crew on board", "любой член экипажа" },
            { "blocked: ", "мешает запуску: " },
            { "crew ", "нужен член экипажа: " },
            { "d", "д" },
            { "data ", "данные: " },
            { "file", "файл" },
            { "h", "ч" },
            { "has to be in the shadow of a body", "корабль должен быть в тени небесного тела" },
            { "idle", "ожидание" },
            { "lab: ", "лаб.: " },
            { "m", "мин" },
            { "missing resources", "не хватает ресурсов" },
            { "no electric charge", "нет электричества" },
            { "no free storage on board", "нет места в хранилище" },
            { "no laboratory", "нет лаборатории" },
            { "no link to the DSN", "нет связи с ЦДКС" },
            { "no samples to analyse", "нет образцов для анализа" },
            { "no scientist in this part", "в модуле нет учёного" },
            { "no storage for results", "нет места для результатов" },
            { "no storage space", "нет места" },
            { "no subject", "нет объекта исследования" },
            { "no working antenna", "нет рабочей антенны" },
            { "none", "нет" },
            { "not available here", "здесь недоступно" },
            { "not possible here (", "здесь недоступно (" },
            { "nothing to send", "нет данных для передачи" },
            { "off", "выкл." },
            { "on", "вкл." },
            { "only ", "только " },
            { "ready, nothing flagged to send", "связь есть, очередь пуста" },
            { "recovering after a reset, ", "подготовка после перезарядки, " },
            { "recovering, ", "подготовка, " },
            { "science on vessels", "обзор кораблей" },
            { "stopped", "остановлен" },
            { "subject complete", "исследование завершено" },
            { "sunlight", "солнечный свет" },
            { "supplies used up", "материалы кончились" },
            { "supplies used up, needs a reset by ", "материалы исчерпаны. Для перезарядки нужен " },
            { "supplies used up, reset required (", "материалы кончились, нужна перезарядка (" },
            { "switched off", "выключена" },
            { "transmitting", "передача" },
            { "unknown experiment definition", "неизвестный эксперимент" },
            { "unknown subject", "неизвестная тема" },
            { "unlimited", "без ограничений" },
            { "waiting for shadow", "ожидание тени" },
            { "where they are sent (files) or analysed (samples) like the rest.</color>", "После этого файлы можно передать, а образцы — изучить.</color>" },
            { "y", "г" },
        };
    }
}
