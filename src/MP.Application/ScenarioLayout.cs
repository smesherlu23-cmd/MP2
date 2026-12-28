using MP.Domain;
using MP.Engine;

namespace MP.Application;

/// <summary>Операции над черновиком схемы. Ссылки на исходные массивы остаются неизменными.</summary>
public static class ScenarioLayout
{
    // Первый шаг проверяет только участников на старте. При отложенных перемещениях
    // проверяем сценарий до конца на отдельном экземпляре, не затрагивая архив.
    public static void Validate(Scenario scenario,CancellationToken cancel=default)
    {
        cancel.ThrowIfCancellationRequested();
        var battle=new Battle(scenario);
        battle.Step();
        if (!scenario.Orders.Any(o=>o.Route is { Length: >0 } || o.Meter!=null || o.Fallback is { Length: >0 })) return;
        if (!scenario.Orders.Any(o=>o.AtSeconds>0 || o.Fallback is { Length: >0 }) &&
            !scenario.Groups.Any(g=>g.ArrivalSeconds>0) && scenario.Flights is not { Length: >0 } &&
            scenario.Transfers is not { Length: >0 }) return;
        while (!battle.Finished)
        {
            cancel.ThrowIfCancellationRequested();
            battle.Step();
        }
    }

    private static Point Find(Scenario s, string id) => s.Points.FirstOrDefault(p=>p.Id==id)
        ?? throw new ArgumentException($"Участок «{id}» не найден.");

    private static Formation Group(Scenario s,string id) => s.Groups.FirstOrDefault(g=>g.Id==id)
        ?? throw new ArgumentException($"Группа «{id}» не найдена.");

    private static void Check(Point p)
    {
        if (string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.Terrain))
            throw new ArgumentException("Укажите название участка и тип местности.");
        if (p.Length<=0 || p.SpeedLimit<=0 || p.VisibleLimit is <=0 || p.Visibility is <-100 or >100)
            throw new ArgumentException("Длина, скорость и дальность должны быть положительными. Поправка видимости от −100 до 100.");
    }

    public static Scenario Add(Scenario s, Point p)
    {
        Check(p);
        if (s.Points.Any(x=>x.Id==p.Id)) throw new ArgumentException($"Участок «{p.Id}» уже есть на схеме.");
        return s with { Points=[..s.Points,p] };
    }

    public static Scenario Edit(Scenario s, Point p)
    {
        Check(p);
        var old=Find(s,p.Id);
        if (old==p) return s;
        if (s.Groups.Any(g=>g.Point==p.Id && g.Meter>p.Length) ||
            (s.Depots??[]).Any(d=>d.Point==p.Id && d.Meter>p.Length))
            throw new ArgumentException("При такой длине группа или склад окажутся за границей участка.");
        return s with { Points=s.Points.Select(x=>x.Id==p.Id?p:x).ToArray() };
    }

    public static Scenario Remove(Scenario s, string id)
    {
        Find(s,id);
        if (s.Points.Length==1) throw new ArgumentException("В сценарии нужен хотя бы один участок.");
        if (s.Links.Any(l=>l.From==id || l.To==id) || s.Groups.Any(g=>g.Point==id) ||
            s.Orders.Any(o=>o.Route?.Contains(id)==true || o.Fallback?.Contains(id)==true) ||
            s.Objectives.Any(o=>o.Points?.Contains(id)==true) || (s.Depots??[]).Any(d=>d.Point==id) ||
            (s.Barrages??[]).Any(b=>b.Point==id) || (s.Flights??[]).Any(f=>f.Point==id))
            throw new ArgumentException($"Участок «{id}» используется. Сначала перенесите объекты и уберите ссылки на него.");
        return s with { Points=s.Points.Where(p=>p.Id!=id).ToArray() };
    }

    public static bool Connected(Scenario s,string from,string to) => s.Links.Any(l=>
        l.From==from && l.To==to || !l.OneWay && l.From==to && l.To==from);

    public static Scenario Connect(Scenario s,Link link)
    {
        Find(s,link.From);
        Find(s,link.To);
        if (link.From==link.To) throw new ArgumentException("Выберите другой участок.");
        if (Connected(s,link.From,link.To) || !link.OneWay && Connected(s,link.To,link.From))
            throw new ArgumentException("Это направление уже занято. Чтобы изменить связь, сначала удалите её.");
        return s with { Links=[..s.Links,link] };
    }

    public static Scenario Disconnect(Scenario s, Link link)
    {
        if (!s.Links.Contains(link)) throw new ArgumentException("Связь уже удалена.");
        return s with { Links=s.Links.Where(l=>l!=link).ToArray() };
    }

    public static Scenario Place(Scenario s,string group,string point,int meter)
    {
        var existing=Group(s,group);
        var site=Find(s,point);
        if (meter<0 || meter>site.Length) throw new ArgumentException($"Укажите отметку от 0 до {site.Length} м.");
        var next=existing with { Point=point,Meter=meter };
        if (existing==next) return s;
        return s with { Groups=s.Groups.Select(g=>g.Id==group?next:g).ToArray() };
    }

    // Меняем только начальный приказ этой группы. Личные и отложенные приказы остаются в силе.
    public static Scenario Route(Scenario s,string group,IReadOnlyList<string> waypoints)
    {
        var from=Group(s,group).Point;
        if (waypoints.Count==0) throw new ArgumentException("Добавьте участок назначения.");
        foreach (var to in waypoints)
        {
            Find(s,to);
            if (!Connected(s,from,to)) throw new ArgumentException($"Нет перехода «{from}» → «{to}».");
            from=to;
        }
        var index=Array.FindIndex(s.Orders,o=>o.Target==group && o.AtSeconds==0);
        var order=new Order(group,Mission.Move,[..waypoints]);
        return s with { Orders=index<0 ? [..s.Orders,order] :
            s.Orders.Select((o,i)=>i==index?order:o).ToArray() };
    }
}
