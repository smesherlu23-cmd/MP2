using MP.Domain;
using MP.Engine;

namespace MP.Application;

// Эффективные показатели следуют правилам Unit. Значения комплекта заменяют
// базовые параметры действия, а защита суммируется с защитой образца.
public sealed record UnitDesign(Model Model, Gear? Kit)
{
    public static UnitDesign From(RuleSet rules, int index)
    {
        var model=rules.Models[index];
        return new(model,rules.Catalogue?.SingleOrDefault(g=>g.Id==model.Equipment));
    }

    public int Chance => Kit?.Chance ?? Model.Chance;
    public int Power => Kit?.Power ?? Model.Power;
    public int Spread => Kit?.Spread ?? Model.Spread;
    public int Protection => checked(Model.Protection + (Kit?.Protection??0));
    public int AirDefense => Math.Max(Model.AirDefense,Kit?.AirDefense??0);
    public int Observation => Kit?.ObservationBonus??0;

    public Gear Profile => Kit ?? new Gear("", "standard",Model.Chance,Model.Power,Model.Spread);

    public UnitDesign WithKit(Gear? kit) => this with { Model=Model with { Equipment=kit?.Id }, Kit=kit };

    public UnitDesign Modify(Gear gear) => Profile == gear ? this : this with { Kit=gear with { Id="" } };

    public Scenario Apply(Scenario source, int index, string? copyName=null, string? assignGroup=null)
    {
        var rules=source.Rules;
        var original=rules.Models[index];
        bool copy=copyName!=null;
        var id=copy ? copyName!.Trim() : original.Id;
        if (id.Length==0 || copy && rules.Models.Any(m=>m.Id==id))
            throw new ArgumentException("Введите уникальное имя нового образца.");
        if (original.Id!=Model.Id || original.Kind!=Model.Kind)
            throw new ArgumentException("Выбран другой образец. Откройте конструктор заново.");
        if (Model.Protection>10000 || Model.AirDefense is <0 or >100)
            throw new ArgumentException("Проверьте защиту и ПВО образца.");
        var catalog=rules.Catalogue;
        var model=Model with { Id=id };
        if (Kit!=null)
        {
            // Отдельное значение вместо изменения общего комплекта других групп.
            // При повторном сохранении берём уже существующий эквивалент.
            // Если в каталоге две одинаковые записи, при возврате к исходным
            // параметрам оставляем ссылку на выбранную пользователем запись.
            bool Matches(Gear g) => g with { Id=Kit.Id } == Kit;
            var kit=catalog?.FirstOrDefault(g=>g==Kit) ??
                catalog?.FirstOrDefault(g=>g.Id==model.Equipment && Matches(g)) ??
                catalog?.FirstOrDefault(Matches);
            if (kit==null)
            {
                // В старых сценариях встречаются свободные подписи без записи
                // в каталоге. Новый комплект не должен менять чужие параметры.
                var reserved=(catalog??[]).Select(g=>g.Id)
                    .Concat(rules.Models.Select(m=>m.Equipment).OfType<string>())
                    .Concat((source.Overrides??[]).Select(o=>o.Equipment).OfType<string>())
                    .ToHashSet(StringComparer.Ordinal);
                string name=id+" · комплект";
                for (int n=2;reserved.Contains(name);n++) name=$"{id} · комплект {n}";
                kit=Kit with { Id=name };
                catalog=[..catalog??[],kit];
            }
            model=model with { Equipment=kit.Id };
        }
        var models=copy ? rules.Models.Append(model).ToArray() : rules.Models.ToArray();
        if (!copy) models[index]=model;
        var groups=source.Groups;
        if (assignGroup!=null)
        {
            if (!copy || !groups.Any(g=>g.Id==assignGroup && g.Units.Any(u=>u.Model==original.Id)))
                throw new ArgumentException("Выберите группу, использующую исходный образец.");
            groups=groups.Select(g=>g.Id!=assignGroup ? g : g with
            {
                Units=g.Units.Select(b=>b.Model==original.Id ? b with { Model=model.Id } : b).ToArray()
            }).ToArray();
        }
        var result=source with { Rules=rules with { Models=models, Catalogue=catalog }, Groups=groups };
        new Battle(result).Step();
        return result;
    }
}
