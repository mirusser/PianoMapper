namespace PianoMapper.Web.Importing;

/// <summary>What the server needs to know of an import to give it a place in its line.</summary>
/// <param name="Id">A new one for every import. It asks for the import's place, and gives it back.</param>
/// <param name="Browser">Always the same in one browser, which can only have one import at a time.</param>
internal sealed record ImportTicket(Guid Id, Guid Browser);
