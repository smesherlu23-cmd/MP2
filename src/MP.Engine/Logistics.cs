using MP.Domain;

namespace MP.Engine;

internal sealed class Logistics
{
    private sealed record Job(Unit Worker, Unit Patient, Service Type, Position Destination,
        long Started, long Due, string? WorkId = null);
    private sealed record Store(Depot Spec)
    {
        internal int Left = Spec.Amount;
        internal bool Present;
    }

    private readonly World world;
    private readonly Unit[] services;
    private readonly Store[] stores;
    private readonly List<Job> jobs = [];
    private readonly Dictionary<Unit, Item> dropped = [];
    private readonly Dictionary<Unit, (Unit Picker, long Due)> collecting = [];
    private readonly HashSet<string> started = [];
    private readonly ServiceRoutes routes;
    private readonly Resupply resupply;
    private readonly Dictionary<Unit, long> requested = [];
    private readonly HashSet<Unit> ammunitionRequests = [];
    internal long Next { get; private set; } = long.MaxValue;

    internal Logistics(World world)
    {
        this.world = world;
        services = world.Actors.Where(u => u.Model.Service != Service.None).ToArray();
        stores = (world.Input.Depots ?? []).OrderBy(d => d.Id, StringComparer.Ordinal).Select(d => new Store(d)).ToArray();
        routes = new(world);
        resupply = new(world, routes);
    }

    internal bool Recoverable(string side) => jobs.Any(j => j.Worker.Side == side &&
        (j.Type == Service.Repair || j.Type == Service.Medic && j.Patient.Wound == Condition.Light));

    internal Stock[] Stocks() => stores.Select(s => new Stock(s.Spec.Id, s.Left,
        s.Spec.Amount - s.Left, s.Present)).ToArray();

    internal Item[] Inventory() => world.Units.Values.Where(u => u.Equipment != null)
        .OrderBy(u => u.Id, StringComparer.Ordinal).Select(u => dropped.GetValueOrDefault(u) ??
            new Item("kit/" + u.Id, u.Id, u.Equipment!, u.Id, null, u.Ammo, false, u.EquipmentBroken)).ToArray();

    internal void Update(Encounters encounters, Actions actions)
    {
        Next = long.MaxValue;
        foreach (var u in world.Actors)
        {
            if (!u.Active || u.Dropped || u.Capacity == 0 || u.Model.Service == Service.Supply ||
                u.Ammo >= u.Capacity) ammunitionRequests.Remove(u);
            else if (ammunitionRequests.Add(u))
                world.Log.Add(new(world.Now, "supply-request", u.Id, Point: u.Point, Detail: u.AmmoType,
                    Value: u.Capacity - u.Ammo));
        }
        if (services.Length != 0) routes.Refresh(encounters);
        foreach (var job in jobs.ToArray())
        {
            var (worker, patient, type, position, since, due, workId) = job;
            bool interrupted = !worker.Active || !patient.InField ||
                type == Service.Repair && patient.Lost ||
                type == Service.Medic && patient.Wound == Condition.Heavy ||
                type != Service.Engineer && (patient.Location != position || Trip(worker, patient) == null);
            if (!interrupted && due > world.Now) { Wake(due); continue; }
            jobs.Remove(job);
            worker.Work = null;
            patient.HelpAssigned = false;
            if (interrupted)
            {
                if (workId != null) started.Remove(workId);
                world.Log.Add(new(world.Now, "service-stop", worker.Id, patient.Id, patient.Point, type.ToString(),
                    (int)((world.Now - since) / 1000)));
                continue;
            }
            switch (type)
            {
                case Service.Engineer: world.Completed.Add(workId!); break;
                case Service.Medic: patient.Treated = true; break;
                case Service.Repair:
                    patient.Immobilized = patient.EquipmentBroken = false;
                    requested.Remove(patient);
                    break;
                case Service.Evacuation:
                case Service.Recovery:
                    patient.Evacuated = true;
                    patient.Point = worker.Point;
                    patient.Offset = worker.Offset;
                    patient.House = worker.House;
                    foreach (var c in patient.Crew.Where(c => c.InField))
                    {
                        c.FollowVehicle();
                        c.Evacuated = true;
                        world.Log.Add(new(world.Now, "crew-evacuated", c.Id, worker.Id, worker.Point));
                    }
                    break;
            }
            world.Log.Add(new(world.Now, "service-end", worker.Id, workId ?? patient.Id, patient.Point, type.ToString()));
        }
        foreach (var w in (world.Input.Works ?? []).OrderBy(w => w.Id, StringComparer.Ordinal))
        {
            if (started.Contains(w.Id)) continue;
            long time = w.AtSeconds * 1000L;
            if (time > world.Now) { Wake(time); continue; }
            var engineer = world.Units[w.Engineer];
            if (!engineer.Active || engineer.Busy || engineer.Receiving || actions.IsBusy(engineer)) continue;
            started.Add(w.Id);
            Start(engineer, engineer, Service.Engineer, w.DurationSeconds * 1000L, w.Id);
        }

        if (services.Length != 0)
        {
            var waiting = world.Units.Values.Where(u => u.InField && (u.Wound != Condition.Fit ||
                u.Model.Kind == Kind.Vehicle && !u.Lost && (u.Immobilized || u.EquipmentBroken || !u.Manned))).ToArray();
            foreach (var u in waiting)
                if (requested.TryAdd(u, world.Now) && u.Model.Kind == Kind.Vehicle)
                    world.Log.Add(new(world.Now, "repair-request", u.Id, Point: u.Point));
            var queue = waiting.OrderBy(u => u.Wound == Condition.Heavy).ThenBy(u => requested[u])
                .ThenBy(u => u.Id, StringComparer.Ordinal).ToArray();
            foreach (var worker in services)
            {
                if (!worker.Active || worker.Busy || worker.Receiving || worker.HelpAssigned || actions.IsBusy(worker) ||
                    worker.Model.Service is Service.Engineer or Service.Supply) continue;
                var type = worker.Model.Service;
                var patient = queue.FirstOrDefault(u => u.Side == worker.Side && u != worker &&
                    !u.HelpAssigned && !u.Busy && !u.Receiving && u.Speed == 0 && (type switch
                    {
                        Service.Medic => u.Wound is Condition.Light or Condition.Medium && !u.Treated,
                        Service.Evacuation => u.Wound >= Condition.Medium,
                        Service.Repair => u.Model.Kind == Kind.Vehicle && !u.Lost &&
                            (u.EquipmentBroken || u.Immobilized),
                        Service.Recovery => u.Model.Kind == Kind.Vehicle && !u.Lost && !u.Mobile &&
                            !u.Crew.Any(c => c.HelpAssigned),
                        _ => false
                    }) && u.Vehicle?.HelpAssigned != true && Trip(worker, u) != null);
                if (patient == null) continue;
                Start(worker, patient, type, world.Rules.ServiceSeconds * 1000L + Trip(worker, patient)!.Value);
            }
        }
        foreach (var s in stores) Supply(s, actions);
        foreach (var worker in services.Where(w => w.Model.Service == Service.Supply))
            Wake(resupply.FromWorker(worker, actions));
        if (world.Rules.Collect) Collect(actions);
    }

    private long? Trip(Unit worker, Unit patient) => worker.Model.Service == Service.Medic &&
        worker.Accessible(patient) ? 0 : routes.RoundTrip(worker, patient);

    private void Start(Unit worker, Unit patient, Service type, long duration, string? workId = null)
    {
        worker.Work = type switch
        {
            Service.Medic => "Оказывает помощь", Service.Evacuation => "Эвакуация",
            Service.Recovery => "Вывоз машины", Service.Repair => "Ремонт", _ => "Инженерные работы"
        };
        patient.HelpAssigned = true;
        jobs.Add(new(worker, patient, type, patient.Location, world.Now, world.Now + duration, workId));
        world.Log.Add(new(world.Now, "service-start", worker.Id, workId ?? patient.Id, patient.Point, type.ToString()));
        Wake(world.Now + duration);
    }

    private void Wake(long due) => Next = Math.Min(Next, due);

    private void Supply(Store s, Actions actions)
    {
        var d = s.Spec;
        if (!s.Present)
        {
            if (d.AtSeconds * 1000L > world.Now) { Wake(d.AtSeconds * 1000L); return; }
            s.Present = true;
            world.Log.Add(new(world.Now, "delivery", d.Id, d.Side, d.Point, d.AmmoType, d.Amount));
        }
        Wake(resupply.FromStore(d, ref s.Left, actions));
    }

    private void Collect(Actions actions)
    {
        foreach (var u in world.Actors.Where(u => u.InField && u.Model.Kind == Kind.Person &&
                     u.Wound >= Condition.Medium && u.Equipment != null && !dropped.ContainsKey(u)))
        {
            dropped[u] = new("kit/" + u.Id, u.Id, u.Equipment!, null, u.Location, u.Ammo, false, u.EquipmentBroken);
            u.Dropped = true;
            u.Ammo = 0;
            world.Log.Add(new(world.Now, "dropped", u.Id, Point: u.Point));
        }
        var pickers = world.Actors.Where(u => u.Active && u.Model.Kind == Kind.Person &&
                !u.Busy && !u.HelpAssigned && !u.Receiving && !actions.IsBusy(u) && u.Speed == 0)
            .ToLookup(u => u.Location);
        var defended = world.Actors.Where(u => u.Active && u.Equipped)
            .Select(u => (u.Side, u.Location)).ToHashSet();
        foreach (var (original, item) in dropped.ToArray())
        {
            if (item.Location == null) continue;
            bool blocked = defended.Contains((original.Side, item.Location));
            if (collecting.TryGetValue(original, out var work))
            {
                var picker = work.Picker;
                if (blocked || !picker.Active || picker.Location != item.Location)
                {
                    collecting.Remove(original);
                    picker.Work = null;
                    world.Log.Add(new(world.Now, "pickup-cancel", picker.Id, original.Id, item.Location.Point));
                }
                else if (work.Due <= world.Now)
                {
                    picker.Work = null;
                    collecting.Remove(original);
                    dropped[original] = item with { Location = null, Owner = picker.Id, Trophy = true };
                    world.Log.Add(new(world.Now, "trophy", picker.Id, original.Id, picker.Point, item.Equipment, item.Ammo));
                    continue;
                }
                else { Wake(work.Due); continue; }
            }
            if (blocked) continue;
            var collector = pickers[item.Location].FirstOrDefault(u => u.Side != original.Side && !u.Busy);
            if (collector == null) continue;
            collector.Work = "Подбор имущества";
            long due = world.Now + world.Rules.ServiceSeconds * 1000L;
            collecting.Add(original, (collector, due));
            world.Log.Add(new(world.Now, "pickup-start", collector.Id, original.Id, collector.Point));
            Wake(due);
        }
    }
}
