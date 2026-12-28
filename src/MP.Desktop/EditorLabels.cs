using Condition = MP.Domain.Condition;
using Point = MP.Domain.Point;

namespace MP.Desktop;

public sealed partial class Editor
{
    private static string Translate(object value) => value switch
    {
        Radio.Everyone => "Рации у всех", Radio.Officers => "Только у офицеров",
        Kind.Person => "Боец", Kind.Vehicle => "Машина",
        Access.Passage => "Только переход", Access.Observe => "Переход и обзор",
        Access.Direct => "Переход, обзор и прямой огонь",
        Mission.Hold => "Удерживать", Mission.Move => "Перейти", Mission.Occupy => "Занять",
        Mission.Reserve => "Резерв", Mission.Withdraw => "Отойти",
        Contact.Continue => "Продолжить", Contact.Stop => "Остановиться", Contact.Withdraw => "Отойти",
        Goal.Control => "Захват", Goal.Hold => "Удержание", Goal.Arrive => "Прибытие",
        Goal.Preserve => "Сохранение состава", Goal.Narrative => "Сюжетная задача",
        Service.None => "Без службы", Service.Medic => "Медик", Service.Evacuation => "Эвакуация людей",
        Service.Repair => "Ремонт", Service.Recovery => "Вывоз машин", Service.Engineer => "Инженер",
        Service.Supply => "Снабжение",
        Condition.Fit => "В строю", Condition.Light => "Лёгкое", Condition.Medium => "Среднее",
        Condition.Heavy => "Тяжёлое · погиб",
        Machine.Intact => "Исправна", Machine.Damaged => "Повреждена",
        Machine.Disabled => "Недоступна", Machine.Lost => "Потеряна",
        Outcome.Success => "Выполнена", Outcome.Partial => "Частично", Outcome.Failure => "Провалена",
        Outcome.ForGM => "Оценит ГМ",
        true => "Да", false => "Нет", _ => value.ToString() ?? ""
    };

    private string FieldName(string property) => property switch
    {
        "Id" => page.Entity == typeof(Scenario) ? "Название боя" : "Название",
        "LimitSeconds" => "Лимит боя, с", "Seed" => "Начальное число генератора",
        "IntervalSeconds" => page.Entity == typeof(RuleSet) ? "Интервал наблюдения, с" : "Интервал залпов, с",
        "ActionSeconds" => "Длительность действия, с", "Dice" => "Кубик", "Influence" => "Влияние кубика, %",
        "Observation" => "Наблюдение, %", "MovingBonus" => "Поправка за движение", "LargeGroup" => "Порог крупной группы",
        "VisibleBonus" => "За численность, п. п.", "WatchBonus" => "За длительность, п. п.",
        "WatchSeconds" => "Время до максимума, с", "ObservationBonus" => "Поправка к обзору, п. п.",
        "OnBoardInjuryChance" => "Ранение на борту, %",
        "Conditions" => "Общая поправка", "Radio" => "Связь", "ServiceSeconds" => "Работа службы, с",
        "ReportSeconds" => "Задержка донесения, с", "Weather" => "Поправка за погоду",
        "Light" => "Поправка за свет", "WoundPenalty" => "Штраф за ранение", "Collect" => "Подбирать трофеи",
        "Kind" => "Вид участника", "Speed" => "Скорость, м/с", "Protection" => "Защита", "Ammo" => "Боезапас",
        "Chance" => "Базовый шанс, %", "Power" => "Сила", "Spread" => "Разброс", "Equipment" => "Комплект",
        "CrewModel" => "Вид члена экипажа", "CrewCount" => "Мест в экипаже", "MinimumCrew" => "Минимум для работы",
        "Officer" => "Офицер", "Service" => "Служба", "AirDefense" => "ПВО, %", "Picture" => "Фотография",
        "Length" => "Длина, м", "Terrain" => "Местность", "SpeedLimit" => "Макс. скорость, м/с",
        "Open" => "Открытая местность", "Visibility" => "Поправка к обзору", "RearOf" => "Тыл стороны",
        "District" => "Шаблон застройки", "VisibleLimit" => "Лимит видимых участников",
        "From" => "Из точки", "To" => "В точку", "Access" => "Прямой режим", "Reverse" => "Обратный режим",
        "OneWay" => "В одну сторону", "Requires" => "После окончания работ",
        "Side" => "Сторона", "Point" => "Точка", "Meter" => "Отметка, м", "ArrivalSeconds" => "Время прибытия, с",
        "Player" => "Игрок", "Detachment" => "Отряд", "Unit" => "Личный номер",
        "Name" => "Имя", "Training" => "Подготовка", "Wound" => "Ранение", "Treated" => "Помощь оказана",
        "Machine" => "Состояние машины", "Offline" => "Нет связи", "Immobilized" => "Нет подвижности",
        "Broken" => "Оснащение повреждено", "Captor" => "В плену у стороны", "Surrendered" => "Сдался",
        "Target" => "Кому", "Mission" => "Действие", "Route" => "Маршрут", "OnContact" => "При контакте",
        "AtSeconds" => "Время от начала, с", "Delivered" => "Приказ получен", "Text" => "Текст приказа",
        "After" => "Ждать события", "Together" => "Прибыть вместе", "WaitSeconds" => "Ждать не более, с",
        "Fallback" => "Маршрут отхода", "BreakBelow" => "Отход при составе ниже, %",
        "Units" => "Участники", "ToGroup" => "Куда перевести", "Goal" => "Условие", "Points" => "Точки",
        "Group" => "Группа", "Required" => "Требуется участников", "UntilSeconds" => "Удержать до, с",
        "Strict" => "Должна прибыть вся группа",
        "AmmoType" => "Тип боеприпасов", "Accuracy" => "Точность, %", "BuildingDamage" => "Урон зданиям",
        "Profile" => "Шаблон поддержки", "Count" => "Залпы", "Cancelled" => "Отменить серию",
        "Aircraft" => "Машина", "Crew" => "Группа экипажа", "Passengers" => "Группа пассажиров",
        "DelaySeconds" => "Задержка, с", "Houses" => "Число зданий", "EntrySeconds" => "Вход / выход, с",
        "Durability" => "Прочность", "Amount" => "Запас", "Engineer" => "Номер инженера",
        "DurationSeconds" => "Длительность, с", "Objective" => "Задача", "Outcome" => "Итог", "Reason" => "Обоснование",
        _ => property
    };

    private static string? Explain(string property) => property switch
    {
        "Id" => "Название служит идентификатором. При переименовании связанные записи обновятся.",
        "Target" => "Приоритет имеет личный приказ, затем приказ группы, затем всей стороны.",
        "Dice" => "Две средние грани не дают поправки.",
        "Influence" => "При нуле останутся индивидуальные проверки.",
        "Equipment" => "Выберите предмет из каталога или укажите подпись комплекта.",
        "Treated" => "Лёгкое ранение после помощи позволяет продолжать действия со штрафом.",
        "ArrivalSeconds" => "При нуле группа участвует с начала боя.",
        "Service" => "Служба определяет, какую помощь участник может оказать другим.",
        "Together" => "Группа будет ждать временно задержанного участника.",
        "WaitSeconds" => "Срок задаётся от момента выдачи приказа.",
        "ReportSeconds" => "Донесение сообщит о контакте, но не даст личного обзора.",
        "WoundPenalty" => "В процентных пунктах после помощи.",
        "After" => "При отмене события группа продолжит ждать.",
        "Meter" => "Отсчёт от общего начала точки для обеих сторон.",
        "Profile" => "Параметры находятся в разделе «Поддержка» на вкладке «Профили».",
        "VisibleLimit" => "Оставьте поле пустым, чтобы не ограничивать число видимых участников.",
        "Strict" => "Прибытие части группы считается неудачей. Требуемое число равно полному составу.",
        "VisibleBonus" => "Тестовая поправка от 0 до 100. Растёт от нуля за одного видимого участника до максимума за крупную группу.",
        "WatchBonus" => "Тестовая поправка от 0 до 100 за непрерывное наблюдение участка. Перерыв сбрасывает накопленное время.",
        "WatchSeconds" => "Через сколько секунд наблюдения действует полная поправка за длительность.",
        "ObservationBonus" => "Тестовая поправка исправного комплекта от −100 до 100. Складывается с подготовкой его владельца.",
        "OnBoardInjuryChance" => "Тестовый шанс от 0 до 100 для каждого пассажира и члена экипажа при повреждении машины.",
        "Required" => "Без заданного количества учитывается весь состав.",
        "UntilSeconds" => "По умолчанию позицию нужно удерживать до конца боя.",
        "Prefix" => "Уникальный префикс личных номеров. Например, U1 даёт U1-0001.",
        "Power" or "Protection" or "Spread" => "Условные единицы набора правил.",
        "Seed" => "Одинаковое число и одинаковые данные воспроизводят расчёт.",
        _ => null
    };

    private IEnumerable<string> Suggestions(string key)
    {
        var groups = Rows<Formation>();
        IEnumerable<string> sides = groups.Select(g => g.Side).Distinct();
        IEnumerable<string> formations = groups.Select(g => g.Id);
        IEnumerable<string> points = Rows<Point>().Select(p => p.Id);
        return key switch
        {
            "Side" or "RearOf" or "Captor" => sides,
            "Player" => groups.Select(g => g.Player).OfType<string>().Distinct(),
            "Detachment" => groups.Select(g => g.Detachment).OfType<string>().Distinct(),
            "From" or "To" or "Point" or "Route" or "Fallback" or "Points" => points,
            "Target" => sides.Concat(formations).Concat(Numbers(false)),
            "Unit" => Numbers(true),
            "Units" => Numbers(false),
            "Engineer" => Numbers(false, true),
            "Group" or "ToGroup" or "Crew" or "Passengers" => formations,
            "Equipment" => Rows<Gear>().Select(x => x.Id),
            "CrewModel" => Rows<Model>().Where(m => m.Kind == Kind.Person).Select(m => m.Id),
            "District" => Rows<District>().Select(x => x.Id),
            "Profile" => Rows<SupportProfile>().Select(x => x.Id),
            "Requires" => Rows<Work>().Select(x => x.Id),
            "After" => Rows<Work>().Select(x => x.Id).Concat(Rows<Barrage>().Select(x => x.Id)).Concat(Rows<Flight>().Select(x => x.Id)),
            "AmmoType" => Rows<Gear>().Select(g => g.AmmoType).Append("standard").Distinct(),
            "Objective" => Rows<Objective>().Select(g => g.Id),
            _ => []
        };
    }

    private IEnumerable<string> Numbers(bool crew, bool engineer = false)
    {
        var models = Rows<Model>();
        foreach (var b in Rows<Formation>().SelectMany(g => g.Units))
        {
            var model = models.FirstOrDefault(m => m.Id == b.Model);
            if (engineer && model?.Service != Service.Engineer) continue;
            for (int i = 1; i <= Math.Min(10000, b.Count); i++)
            {
                string number = $"{b.Prefix}-{i:D4}";
                yield return number;
                if (crew && model != null)
                    for (int j = 1; j <= Math.Min(10000, model.CrewCount); j++)
                        yield return $"{number}/c{j}";
            }
        }
    }
}
