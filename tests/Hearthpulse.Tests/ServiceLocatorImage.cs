namespace Hearthpulse.Tests;

/// <summary>Where a hand-built client keeps the service locator that holds its services.</summary>
public enum ServiceRoot
{
    /// <summary>
    /// Reached only through the scratch list <c>HearthstoneJobs.s_dependencyBuilder</c>, whose service dependency
    /// points at the locator; the service manager's statics are empty. The only way in the reads knew before 2026-12-04.
    /// </summary>
    DependencyBuilder,

    /// <summary>
    /// Reached only through <c>Blizzard.T5.Services.ServiceManager.s_runtimeServices</c>; the scratch list holds a
    /// dependency of another kind, as it can whenever the client last built dependencies on no service.
    /// </summary>
    RuntimeServices,

    /// <summary>Reached only through the service manager's dynamic services (<c>s_dynamicServices.m_serviceLocator</c>).</summary>
    DynamicServices,
}

/// <summary>
/// The client's service locator in a hand-built image (<see cref="MonoImageBuilder"/>): a dictionary of service
/// records by type name, with the service manager in its own assembly (Blizzard.T5.ServiceLocator) and the scratch
/// list of Assembly-CSharp, in the layout found in the client's assemblies on 2026-12-04 (docs/collection.md).
/// </summary>
internal static class ServiceLocatorImage
{
    // Mono type codes of the fields below.
    private const byte I4 = 0x08, String = 0x0E, Class = 0x12, SzArray = 0x1D;

    private const string T5 = "Blizzard.T5.ServiceLocator";

    public static void Add(MonoImageBuilder b, ServiceRoot root, IReadOnlyList<(string Name, ulong Service)> services)
    {
        var objects = b.ArrayClass("Object[]", 8);
        var entries = b.ArrayClass("Entry[]", 24);
        var list = b.Class("System.Collections.Generic.List`1", ("_items", 16, false, SzArray), ("_size", 24, false, I4));
        var dictionary = b.Class("System.Collections.Generic.Dictionary`2", ("_entries", 16, false, SzArray), ("_count", 24, false, I4));
        var jobs = b.Class("Hearthstone.HearthstoneJobs", ("s_dependencyBuilder", 8, true, Class));
        var otherDependency = b.Class("Hearthstone.JobDependency", ("m_jobName", 16, false, String));
        var dependency = b.ClassIn(T5, "Blizzard.T5.Services.ServiceDependency", ("m_serviceLocator", 16, false, Class));
        var locator = b.ClassIn(T5, "Blizzard.T5.Services.ServiceLocator", ("m_services", 16, false, Class));
        var dynamicLocator = b.ClassIn(T5, "DynamicServiceLocator", ("m_serviceLocator", 16, false, Class));
        var manager = b.ClassIn(T5, "Blizzard.T5.Services.ServiceManager", ("s_runtimeServices", 8, true, Class), ("s_dynamicServices", 16, true, Class));
        var info = b.ClassIn(T5, "Blizzard.T5.Services.ServiceInfo",
            ("<ServiceTypeName>k__BackingField", 16, false, String), ("<Service>k__BackingField", 24, false, Class));

        // The dictionary's entries are 24 bytes (hash, next, key, value), the value last.
        var records = b.Array(entries, services.Count, 24);
        for (var i = 0; i < services.Count; i++)
        {
            var record = b.Object(info);
            b.Ptr(record + 16, b.MonoString(services[i].Name));
            b.Ptr(record + 24, services[i].Service);
            b.Ptr(b.Element(records, i, 24) + 16, record);
        }

        var serviceDictionary = b.Object(dictionary);
        b.Ptr(serviceDictionary + 16, records);
        b.Int(serviceDictionary + 24, services.Count);
        var serviceLocator = b.Object(locator);
        b.Ptr(serviceLocator + 16, serviceDictionary);

        ulong scratch;
        if (root == ServiceRoot.DependencyBuilder)
        {
            scratch = b.Object(dependency);
            b.Ptr(scratch + 16, serviceLocator);
        }
        else
        {
            scratch = b.Object(otherDependency);
        }

        var builders = b.Array(objects, 1);
        b.Ptr(b.Element(builders, 0), scratch);
        var builderList = b.Object(list);
        b.Ptr(builderList + 16, builders);
        b.Int(builderList + 24, 1);
        b.Ptr(b.Statics(jobs) + 8, builderList);

        var statics = b.Statics(manager);
        if (root == ServiceRoot.RuntimeServices)
        {
            b.Ptr(statics + 8, serviceLocator);
        }
        else if (root == ServiceRoot.DynamicServices)
        {
            var dynamic = b.Object(dynamicLocator);
            b.Ptr(dynamic + 16, serviceLocator);
            b.Ptr(statics + 16, dynamic);
        }
    }
}
