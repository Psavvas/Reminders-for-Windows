namespace Notes.Core;

public static class Samples
{
    // Independently encoded, synthetic gzip document. Two paragraphs with IDs,
    // a deleted character, bold "tea", a supplementary character and timestamps.
    public static Note FormattedNote() => Note.New(Folder.Inbox) with
    {
        Tag = "sample", Title = "Trip", Snippet = "Bring tea 🍋",
        Document = "H4sIAAAAAAACA+NgEJrCxMEgwCDVyyQkHFKUWcDlVJSZl65Qkpqo8GF+b7eUABcLSB6oAkxrMIJFGIEirFJgWoNJSggswirACBZhVWDUYIaqYhPgAYuxabBIiXFxAE34DwT8QNPgbCUZLikuAQZGJmYWVjZ2Dk4ubh5ePn4hJg4hIObQkuVgFRLjYJBg9BJgRAMZS4S1pDnYhERAkkxoACQpy8GMXVIDqpcZp14AHwPwwhkBAAA="
    };

    public static Library Create()
    {
        var library = new Library
        {
            Folders = [new(Folder.Inbox, "Notes"), new("travel", "Travel"), new("home", "Home"), new("work", "Work")]
        };
        void Add(string folder, string title, string body, int hours, bool pinned = false)
        {
            var note = Note.New(folder).Change(title + "\n" + body) with
            {
                FolderId = folder,
                Modified = DateTimeOffset.Now.AddHours(-hours), Tag = "sample"
            };
            library.Notes.Add(note.Id, note);
            if (pinned) library.Pins.Add(note.Id);
        }
        Add("travel", "A weekend in Lisbon", """
            Friday, 18 September
            Leave the bags at the apartment and walk down to the river. Meet Sofia at the ferry terminal at 6.

            Saturday
            • Catch the first tram to Graça
            • Pick up pastéis de nata on the way back
            • Sunset at Jardim do Torel

            Before we leave
            ☑ Download the train tickets
            ☐ Pack the film camera
            ☐ Reserve a table for four
            """, 0, true);
        Add("home", "Farmers’ market", "☑ Eggs\n☐ Peaches\n☐ Basil\n☐ Bread", 4, true);
        Add("work", "Design review", "Try a larger headline on the cover.\nAsk Leo for the new photographs.", 5);
        Add(Folder.Inbox, "Books to borrow", "The Summer Book — Tove Jansson\nThe Snow Leopard — Peter Matthiessen", 27);
        Add("travel", "Campsites near the lake", "North shore has a quiet trail.\nCabin 4 faces east.", 48);
        Add("home", "Lemon olive oil cake", "Zest two lemons into the sugar.\nFold in the olive oil and yogurt.", 72);
        Add("work", "Ideas for October", "A studio visit and a short interview.", 120);
        Add(Folder.Trash, "Old packing list", "Charger, headphones and a book.", 260);
        return library;
    }
}
