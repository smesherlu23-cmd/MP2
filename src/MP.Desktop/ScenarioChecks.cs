namespace MP.Desktop;

internal sealed partial class MainWindow
{
    // Работа через те же поля и команды, что доступны ведущему на странице сценария.
    private void VerifyReviewPage()
    {
        if (current != "review" || !startReady || data.Draft.LimitSeconds != 3600)
            throw new InvalidOperationException("Не открыт исходный часовой сценарий.");
        var initial = data.Draft;
        var before = Files.Write(initial);
        var originalPause = data.PauseEvent;
        T FieldOnPage<T>(string id) where T : FrameworkElement =>
            ((ReviewPage)page.Child).FindName("Review" + id) as T ??
                throw new InvalidOperationException($"На странице сценария нет поля «{id}».");

        var minutes = FieldOnPage<TextBox>("Minutes");
        var seconds = FieldOnPage<TextBox>("Seconds");
        var weather = FieldOnPage<TextBox>("Weather");
        foreach (var (field, invalid) in new[] { (minutes,"текст"), (minutes,"-1"), (seconds,"60"), (weather,"101") })
        {
            string value = field.Text;
            field.Text = invalid;
            ShowPage("field");
            if (startReady || current != "review" || field.Text != invalid || !ReferenceEquals(data.Draft,initial))
                throw new InvalidOperationException("Неверное значение принято или потеряно при переходе из сценария.");
            field.Text = value;
        }

        minutes.Text = seconds.Text = "0";
        if (startReady || CommitReview()) throw new InvalidOperationException("Сохранён сценарий с нулевой длительностью.");
        var options = FieldOnPage<Button>("Duration").ContextMenu.Items.Cast<MenuItem>().ToArray();
        int[] presets = [15,30,60,120];
        if (options.Length != presets.Length) throw new InvalidOperationException("Изменился набор готовых длительностей.");
        for (int i=0; i<presets.Length; i++)
        {
            seconds.Text = "36";
            options[i].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if (!startReady || minutes.Text != presets[i].ToString() || seconds.Text != "00")
                throw new InvalidOperationException($"Не применилась длительность {presets[i]} мин.");
        }

        seconds.Text = "07";
        weather.Text = "-17";
        FieldOnPage<TextBox>("Light").Text = "8";
        FieldOnPage<ComboBox>("Radio").SelectedIndex = (int)Radio.Officers;
        FieldOnPage<ComboBox>("Pause").SelectedIndex = 1;
        var expected = initial with
        {
            LimitSeconds = 7207, Rules = initial.Rules with { Weather = -17, Light = 8, Radio = Radio.Officers }
        };
        ShowPage("field");
        if (current != "field" || Files.Write(data.Store.Draft!) != Files.Write(expected) || data.PauseEvent != "stage-start")
            throw new InvalidOperationException("Обстановка не сохранилась при переходе к участкам боя.");
        ShowPage("review");
        if (FieldOnPage<TextBox>("Seconds").Text != "07" || FieldOnPage<ComboBox>("Pause").SelectedIndex != 1)
            throw new InvalidOperationException("При возврате на страницу потеряны длительность или автопауза.");

        FieldOnPage<TextBox>("Minutes").Text = "60";
        FieldOnPage<TextBox>("Seconds").Text = "00";
        FieldOnPage<TextBox>("Weather").Text = initial.Rules.Weather.ToString();
        FieldOnPage<TextBox>("Light").Text = initial.Rules.Light.ToString();
        FieldOnPage<ComboBox>("Radio").SelectedIndex = (int)initial.Rules.Radio;
        FieldOnPage<ComboBox>("Pause").SelectedIndex = Array.IndexOf(pauses.Values.ToArray(),originalPause ?? "");
        if (!CommitReview() || !startReady || Files.Write(data.Draft) != before ||
            Files.Write(data.Store.Draft!) != before || data.PauseEvent != originalPause)
            throw new InvalidOperationException("Не удалось восстановить исходный сценарий.");
    }
}
