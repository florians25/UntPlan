namespace UntPlan.App.Steuerelemente;

/// <summary>
/// Tabellenspalte mit derselben Auswahlliste wie bei den Absenzen (<see cref="SuchKombi"/>), deren Wert freier Text bleibt: mehrere
/// Kurznamen durch Komma getrennt (Klassen, Lehrkräfte, Räume) bzw. ein neuer Name (Schülergruppe). Die Anzeige bleibt die einer
/// Textzelle (mehrzeilig, Zeilenhöhe nach Inhalt), zum Bearbeiten dient dasselbe Auswahlfeld wie in den Absenzen.
/// </summary>
public sealed class ListenSpalte : DataGridViewColumn
{
    public ListenSpalte() : base(new ListenZelle()) { }

    /// <summary>Einträge der Liste für eine Zelle (ohne den leeren Eintrag), bei jedem Beginn einer Bearbeitung neu gelesen.</summary>
    public Func<DataGridViewCell, IEnumerable<string>> Werte { get; set; } = _ => Array.Empty<string>();

    /// <summary>Mehrere Kurznamen, durch Komma getrennt.</summary>
    public bool Mehrfach { get; set; }

    /// <summary>Ein Text außerhalb der Liste ist erlaubt (neue Schülergruppe).</summary>
    public bool NeuErlaubt { get; set; }

    /// <summary>„Alle Klassen“, „Alle Lehrkräfte außer …“ werden verstanden (Veranstaltungen).</summary>
    public bool AlleErlaubt { get; set; }

    public static ListenSpalte Neu(string name, string kopf, int breite, Func<DataGridViewCell, IEnumerable<string>> werte, bool mehrfach = true, bool neuErlaubt = false, bool alleErlaubt = false) =>
        new() { Name = name, HeaderText = kopf, Width = breite, SortMode = DataGridViewColumnSortMode.NotSortable, Werte = werte, Mehrfach = mehrfach, NeuErlaubt = neuErlaubt, AlleErlaubt = alleErlaubt };

    public override object Clone()
    {
        var c = (ListenSpalte)base.Clone();
        c.Werte = Werte;
        c.Mehrfach = Mehrfach;
        c.NeuErlaubt = NeuErlaubt;
        c.AlleErlaubt = AlleErlaubt;
        return c;
    }

    /// <summary>Zellentext einzeilig für das Eingabefeld (die Tabelle zeigt mehrere Namen untereinander).</summary>
    internal static string Einzeilig(string text) => text.Replace("\r", "").Replace(",\n", ",").Replace("\n", " ");
}

public sealed class ListenZelle : DataGridViewTextBoxCell
{
    public override Type EditType => typeof(DataGridViewComboBoxEditingControl);
    public override Type ValueType => typeof(string);
    public override object DefaultNewRowValue => "";

    public override void InitializeEditingControl(int rowIndex, object? initialFormattedValue, DataGridViewCellStyle dataGridViewCellStyle)
    {
        base.InitializeEditingControl(rowIndex, initialFormattedValue, dataGridViewCellStyle);
        if (DataGridView?.EditingControl is not ComboBox cb || OwningColumn is not ListenSpalte spalte) return;
        // dasselbe Eingabefeld wie bei den Auswahlspalten; dort eingestellte Datenquellen nicht mitnehmen
        if (cb.DataSource != null) cb.DataSource = null;
        cb.DisplayMember = cb.ValueMember = "";
        cb.FlatStyle = FlatStyle.Flat;
        cb.Sorted = false;
        if (cb.DropDownStyle != ComboBoxStyle.DropDown) cb.DropDownStyle = ComboBoxStyle.DropDown;
        cb.BeginUpdate();
        cb.Items.Clear();
        cb.Items.Add("");
        cb.Items.AddRange(spalte.Werte(this).Where(x => x.Length > 0).Distinct().Cast<object>().ToArray());
        cb.EndUpdate();
        cb.Text = ListenSpalte.Einzeilig(initialFormattedValue?.ToString() ?? "");
    }

    /// <summary>F4 und Alt+↓ öffnen die Liste wie in jeder Auswahlspalte.</summary>
    public override bool KeyEntersEditMode(KeyEventArgs e) =>
        e.KeyCode == Keys.F4 && e.Modifiers == Keys.None || e.KeyCode == Keys.Down && e.Modifiers == Keys.Alt || base.KeyEntersEditMode(e);

    /// <summary>Eingabefeld wie in einer Auswahlspalte über die ganze Zelle (nicht an der Textlage einer Textzelle ausgerichtet).</summary>
    public override void PositionEditingControl(bool setLocation, bool setSize, Rectangle cellBounds, Rectangle cellClip, DataGridViewCellStyle cellStyle,
        bool singleVerticalBorderAdded, bool singleHorizontalBorderAdded, bool isFirstDisplayedColumn, bool isFirstDisplayedRow)
    {
        if (DataGridView?.EditingControl is not { } feld) return;
        var r = PositionEditingPanel(cellBounds, cellClip, cellStyle, singleVerticalBorderAdded, singleHorizontalBorderAdded, isFirstDisplayedColumn, isFirstDisplayedRow);
        if (setLocation) feld.Location = r.Location;
        if (setSize) feld.Size = r.Size;
    }
}
