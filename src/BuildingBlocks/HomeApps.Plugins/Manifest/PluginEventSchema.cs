namespace HomeApps.Plugins.Manifest;

/// <summary>
/// The data of one published message. Only declared fields (and identifiers) reach JARVIS's event bus, so declare
/// nothing that not every receiver of the event may read.
/// </summary>
/// <param name="Message">A type also listed in <see cref="PluginEvents.Publishes"/>.</param>
/// <param name="Data">By the field's name in the message's JSON (camel case).</param>
public sealed record PluginEventSchema(Type Message, LocalizedText Title, IReadOnlyDictionary<string, PluginField> Data);
