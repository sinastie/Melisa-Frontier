cmd-maplab-desc = Открывает лабораторию маппера: карты, гриды и сохранения без команд.
cmd-maplab-help = maplab

maplab-title = ЛАБОРАТОРИЯ
maplab-close = Закрыть
maplab-not-allowed = Лаборатория открыта только мапперам.
maplab-unsaved-hint = Столько гридов ещё не сохранено
maplab-room-default = Карта { $map }
maplab-draft = Черновик от { $date }
maplab-game-map = карта игры
maplab-unnamed = Без имени
maplab-sure = Точно?
maplab-undo = Вернуть
maplab-save = Сохранить
maplab-saved = Сохранено

maplab-tab-grids = Гриды
maplab-tab-files = Файлы
maplab-tab-tools = Инструменты
maplab-tab-view = Вид

maplab-kind-ship = Корабль
maplab-kind-station = Станция
maplab-kind-debris = Обломок
maplab-kind-draft = Черновик

maplab-ago-now = только что
maplab-ago-minutes = { $count } мин назад
maplab-ago-hours = { $count } ч назад
maplab-ago-days = { $count ->
    [one] { $count } день назад
    [few] { $count } дня назад
   *[other] { $count } дней назад
}
maplab-size = { $width } на { $height }
maplab-state-saved = сохранён { $ago }
maplab-state-dirty = есть правки
maplab-state-never = ни разу не сохранён

maplab-name-title = Имя, его видно и на радаре
maplab-name-placeholder = Например: Рыбацкий борт
maplab-name-empty = Без имени грид потом не найти
maplab-name-taken = На карте уже есть грид с таким именем
maplab-tag-hint = Нажми, чтобы дать имя
maplab-tag-unnamed = Без имени, нажми и назови

maplab-action-fly = Лететь
maplab-action-rotate = Повернуть
maplab-action-copy = Копия
maplab-action-delete = Удалить
maplab-new-grid = Новый грид
maplab-from-files = Из файлов
maplab-grids-empty = На карте пусто. Начни с нового грида или поставь готовый из файлов.

maplab-find = Найти по имени
maplab-filter-mine = Мои
maplab-filter-all = Всех мапперов
maplab-filter-game = Из игры
maplab-find-nothing = Ничего не нашлось. Поменяй имя в поиске или посмотри работы всех мапперов.
maplab-find-more = { $count ->
    [one] Ещё { $count } карта не поместилась. Уточни имя в поиске.
    [few] Ещё { $count } карты не поместились. Уточни имя в поиске.
   *[other] Ещё { $count } карт не поместились. Уточни имя в поиске.
}
maplab-place = Поставить на эту карту
maplab-place-game = Карту игры лаба не перезапишет: правки сохранятся твоей копией.
maplab-place-version = Поставить
maplab-versions = Прошлые версии
maplab-versions-none = Пока только одна
maplab-version = Версия { $number }, { $ago }
maplab-version-auto = Версия { $number }, { $ago }, автосейв
maplab-version-newest = Последняя, { $ago }

maplab-aim = Работаю с гридом "{ $name }"
maplab-aim-none = Выбери грид кликом на карте
maplab-tool-do = Сделать
maplab-tool-walls = Пол под стенами
maplab-tool-walls-hint = Кладёт обшивку под каждую стену, чтобы не было дыр
maplab-tool-rotations = Выровнять стены и окна
maplab-tool-rotations-hint = Ставит их ровно, если повернулись при стройке
maplab-tool-variants = Оживить плитку
maplab-tool-variants-hint = Меняет одинаковую плитку на варианты с царапинами
maplab-tool-sew = Сшить с соседом
maplab-tool-sew-hint = Соединяет два грида рядом в один
maplab-tool-swap = Заменить плитку
maplab-tool-swap-hint = Весь пол одного вида на другой
maplab-tool-swap-to = на
maplab-tool-swap-do = Заменить

maplab-view-build = Удобно строить
maplab-view-play = Как увидит игрок
maplab-view-names = Имена над гридами
maplab-view-markers = Маркеры
maplab-view-pipes = Кабели и трубы под полом
maplab-view-light = Настоящий свет и тени
maplab-view-mesh = Сетка клеток
maplab-view-space = Свет в космосе вокруг { $light }%

maplab-dock-items = Предметы
maplab-dock-tiles = Плитка
maplab-dock-decals = Декали
maplab-dock-pick = Пипетка
maplab-dock-erase = Ластик
maplab-dock-move = Двигать
maplab-dock-sew = Сшить
maplab-dock-helper = Помощник
maplab-hint-move = Тащи грид мышью, он встанет ровно по клеткам
maplab-hint-pick = Кликни по предмету, и он окажется в руке

maplab-room-rename = Нажми, чтобы переименовать карту
maplab-autosave = Автосейв через { $time }
maplab-save-all = Сохранить всё: { $count }
maplab-save-none = Всё сохранено
maplab-exit = Выйти
maplab-exit-question = { $count ->
    [one] { $count } грид не сохранён. Если выйти сейчас, эти правки останутся только в автосейве.
    [few] { $count } грида не сохранены. Если выйти сейчас, эти правки останутся только в автосейве.
   *[other] { $count } гридов не сохранено. Если выйти сейчас, эти правки останутся только в автосейве.
}
maplab-exit-save = Сохранить и выйти
maplab-exit-anyway = Выйти так
maplab-exit-stay = Остаться

maplab-start-title = Лаборатория маппера
maplab-start-new = Новая карта
maplab-start-name = Имя карты
maplab-start-name-first = Назови карту, и поехали
maplab-start-create = Создать и войти
maplab-start-hint = Карта отдельная и стоит на паузе. Игроки её не видят, раунду она не мешает.
maplab-start-rooms = Сейчас открыты
maplab-start-rooms-none = Пока ни одной карты
maplab-start-room = { $count ->
    [one] { $count } грид
    [few] { $count } грида
   *[other] { $count } гридов
}
maplab-start-room-owner = { $count ->
    [one] { $owner }, { $count } грид
    [few] { $owner }, { $count } грида
   *[other] { $owner }, { $count } гридов
}
maplab-start-enter = Зайти
maplab-start-pick = Выбери работу, чтобы продолжить с последнего сохранения
maplab-start-open = Открыть

maplab-notice-pick-grid = Сначала выбери грид
maplab-notice-name-first = Сначала дай гриду имя
maplab-notice-saved = "{ $name }" сохранён, версия { $version }
maplab-notice-save-failed = "{ $name }" не сохранился. Попробуй ещё раз, а если повторится, напиши хосту
maplab-notice-write-failed = "{ $name }" не записался на диск. Напиши хосту
maplab-notice-room-gone = Этой карты уже нет
maplab-notice-no-ghost = Не вышло зайти на карту. Стань призраком и попробуй снова
maplab-notice-no-file = Этого сохранения уже нет
maplab-notice-load-failed = "{ $name }" не открывается, файл повреждён или устарел
maplab-notice-placed = "{ $name }" на карте
maplab-notice-new = Новый грид готов. Дай ему имя
maplab-notice-copied = Готова копия: "{ $name }"
maplab-notice-copy-failed = Скопировать не вышло
maplab-notice-deleted = Грид удалён с карты
maplab-notice-restored = Грид вернулся на место
maplab-notice-no-neighbour = Рядом некого сшивать. Подвинь соседний грид ближе, до трёх клеток
maplab-notice-sewn = Сшито в один грид
maplab-notice-walls = Обшивка легла под стены: { $count }
maplab-notice-rotations = Стены и окна стоят ровно, поправлено: { $count }
maplab-notice-variants = Плитка перемешана: { $count }
maplab-notice-swapped = Заменено клеток: { $count }
maplab-notice-no-tile = Такой плитки на гриде нет
