# WIP: память окна оверлея (удалить до слияния)

Прототип ни разу не собирался и не запускался: очередь за `heavy.lock` не дошла. Замеров по нему нет.

Вопрос: сколько стоит слоистое окно WPF (`AllowsTransparency="True"`) во весь экран и можно ли заменить его окном с
прозрачностью от DWM (`DwmExtendFrameIntoClientArea(-1)`, `HwndTarget.BackgroundColor = Transparent`,
`WS_EX_LAYERED | WS_EX_TRANSPARENT` с `SetLayeredWindowAttributes(255)`).

- `proto <layered|dwm> check`: маленькое окно над своей подложкой, проверка прозрачности пикселей и пропуска щелчков.
- `proto <layered|layeredsw|dwm>`: память (WS, private, GPU) и процессор во весь экран, по три прогона каждый.
- Только Windows, Hearthstone закрыт.

Что учесть при переносе в `OverlayWindow`:

- у окна DWM пустые места ловят мышь, пока снят `WS_EX_TRANSPARENT` (у слоистого прозрачные пиксели пропускают щелчок
  сами): пересчитывать зону на каждое движение мыши, а не только на тике 33 мс;
- при программном рендере (`RenderMode.SoftwareOnly`) прозрачность DWM не проверена, нужен запасной слоистый режим;
- `Window.Opacity` без `AllowsTransparency` не действует: бенчам `games` и `frames` нужна прозрачность содержимого.

Окно по размеру видимых панелей почти ничего не даст: колода и карты соперника стоят у разных краёв экрана.

Полный замер приложения: `Hearthpulse.Bench games` с `HP_BENCH_ONSCREEN=1`, вклад кэша картинок `HP_BENCH_DROPART=1`.
