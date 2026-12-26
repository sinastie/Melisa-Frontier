cmd-mapassist-desc = Помощник маппера: проверяет энергию и атмос на гриде, показывает ошибки и подсказывает, как починить.
cmd-mapassist-help = mapassist

map-assist-tab-power = Энергия
map-assist-tab-atmos = Атмос
map-assist-ok = ок
map-assist-fold = Свернуть или развернуть
map-assist-no-grid = Рядом нет грида. Поставь первую плитку или подлети к постройке.
map-assist-too-big = Грид слишком большой, проверка на нём отключена.
map-assist-take = Взять: { $item }
map-assist-link = Связать
map-assist-linked = { $count ->
    [one] Привязан { $count } прибор
    [few] Привязано { $count } прибора
   *[other] Привязано { $count } приборов
}
map-assist-linked-none = В комнате нечего привязывать
map-assist-load = Нагрузка
map-assist-load-value = { $load } из { $supply } кВт
map-assist-sealed = Комнат без утечек
map-assist-sealed-value = { $done } из { $total }
map-assist-show-nets = Сети
map-assist-show-zone = Зона питания
map-assist-show-rooms = Комнаты
map-assist-show-dim = Приглушить пол
map-assist-room-none = Снаружи
map-assist-room-number = Комната { $number }

map-assist-step-generator = Генератор на кабеле ВВ
map-assist-step-substation = Подстанция: вход ВВ, выход СВ
map-assist-step-apc = ЛКП: вход СВ, выход НВ
map-assist-step-devices = Приборы в зоне кабеля НВ
map-assist-step-orphans = Без оборванных кусков
map-assist-step-hull = Корпус держит воздух
map-assist-step-supply = Подача: вентиляция в каждой комнате
map-assist-step-exhaust = Отвод: скруббер в каждой комнате
map-assist-step-open-ends = Нет открытых концов труб
map-assist-step-alarms = Сигнализация привязана
map-assist-step-firelocks = Пожарные шлюзы в дверях

map-assist-problem-generator-missing = Генератора нет
map-assist-problem-generator-missing-fix = Поставь его и проведи под ним кабель ВВ
map-assist-problem-generator-loose = Генератор стоит без кабеля
map-assist-problem-generator-loose-fix = Проведи под ним кабель ВВ
map-assist-problem-substation-missing = Подстанции нет
map-assist-problem-substation-missing-fix = Ставь на стык кабелей ВВ и СВ
map-assist-problem-substation-no-input = Подстанция без входа
map-assist-problem-substation-no-output = Подстанция без выхода
map-assist-problem-substation-no-output-fix = Начни под ней кабель СВ
map-assist-problem-apc-missing = ЛКП нет ни одного
map-assist-problem-apc-missing-fix = Вешай в стену, по одному на комнату
map-assist-problem-apc-no-input = ЛКП без питания: { $room }
map-assist-problem-apc-no-output = ЛКП никого не питает: { $room }
map-assist-problem-apc-no-output-fix = Начни под ним кабель НВ и заведи в комнату
map-assist-problem-devices-unpowered = { $room }: { $count ->
    [one] { $count } прибор без тока
    [few] { $count } прибора без тока
   *[other] { $count } приборов без тока
}
map-assist-problem-devices-unpowered-fix = Дотяни кабель НВ, он достаёт на 5 клеток
map-assist-problem-orphan-hv = Кусок кабеля ВВ висит отдельно
map-assist-problem-orphan-hv-fix = Подключи к сети или убери
map-assist-problem-orphan-mv = Кусок кабеля СВ висит отдельно
map-assist-problem-orphan-mv-fix = Подключи к сети или убери
map-assist-problem-orphan-lv = Кусок кабеля НВ висит отдельно
map-assist-problem-orphan-lv-fix = Подключи к сети или убери
map-assist-problem-hull-leak = { $room }: воздух уходит в космос
map-assist-problem-hull-leak-fix = Закрой дыру стеной, окном или шлюзом
map-assist-problem-supply-source-missing = Нет источника воздуха
map-assist-problem-supply-source-missing-fix = Поставь порт на трубу подачи и закрепи на нём баллон с воздухом
map-assist-problem-vent-missing = { $room }: нет вентиляции
map-assist-problem-vent-missing-fix = Поставь на трубу подачи
map-assist-problem-vent-detached = { $room }: вентиляция не подключена
map-assist-problem-vent-wrong-pipe = { $room }: вентиляция не на той трубе
map-assist-problem-exhaust-sink-missing = Некуда отводить
map-assist-problem-exhaust-sink-missing-fix = Поставь порт на трубу отвода и закрепи на нём пустой баллон
map-assist-problem-scrubber-missing = { $room }: нет скруббера
map-assist-problem-scrubber-missing-fix = Поставь на трубу отвода
map-assist-problem-scrubber-detached = { $room }: скруббер не подключён
map-assist-problem-scrubber-wrong-pipe = { $room }: скруббер не на той трубе
map-assist-problem-open-ends = { $count ->
    [one] { $count } открытый конец трубы
    [few] { $count } открытых конца трубы
   *[other] { $count } открытых концов трубы
}
map-assist-problem-open-ends-fix = Дотяни до прибора или убери кусок
map-assist-problem-alarm-missing = { $room }: нет воздушной сигнализации
map-assist-problem-alarm-missing-fix = Повесь на стену комнаты
map-assist-problem-alarm-unlinked = { $room }: сигнализация ни к чему не привязана
map-assist-problem-alarm-unlinked-fix = { $count ->
    [0] Сначала поставь в комнату вентиляцию и скруббер
   *[other] Свяжу с вентиляцией и скрубберами комнаты
}
map-assist-problem-firelock-missing = { $count ->
    [one] { $count } дверь без пожарного шлюза
    [few] { $count } двери без пожарного шлюза
   *[other] { $count } дверей без пожарного шлюза
}
map-assist-problem-firelock-missing-fix = При утечке соседняя комната останется без воздуха

map-assist-route-hv = { $count ->
    [one] Не хватает кабеля ВВ, { $count } клетка
    [few] Не хватает кабеля ВВ, { $count } клетки
   *[other] Не хватает кабеля ВВ, { $count } клеток
}
map-assist-route-hv-near = Кабель ВВ рядом, но не соединён
map-assist-route-hv-lost = Кабель ВВ не доходит от генератора
map-assist-route-mv = { $count ->
    [one] Не хватает кабеля СВ, { $count } клетка
    [few] Не хватает кабеля СВ, { $count } клетки
   *[other] Не хватает кабеля СВ, { $count } клеток
}
map-assist-route-mv-near = Кабель СВ рядом, но не соединён
map-assist-route-mv-lost = Сначала запитай подстанцию
map-assist-route-supply = { $count ->
    [one] Не хватает трубы подачи, { $count } клетка
    [few] Не хватает трубы подачи, { $count } клетки
   *[other] Не хватает трубы подачи, { $count } клеток
}
map-assist-route-supply-near = Труба подачи рядом: поверни к ней или проверь слой
map-assist-route-supply-lost = Труба не доходит до баллона
map-assist-route-exhaust = { $count ->
    [one] Не хватает трубы отвода, { $count } клетка
    [few] Не хватает трубы отвода, { $count } клетки
   *[other] Не хватает трубы отвода, { $count } клеток
}
map-assist-route-exhaust-near = Труба отвода рядом: поверни к ней или проверь слой
map-assist-route-exhaust-lost = Труба не доходит до баллона

map-assist-hint-no-floor = Под клеткой нет пола
map-assist-hint-floor-first = Тут дыра: сначала положи плитку, потом стену
map-assist-hint-floor-only = В стену не встанет, ставь на пол
map-assist-hint-wall-only = Вешают в стену
map-assist-hint-cable-live = Продолжает сеть под током
map-assist-hint-cable-start = Начало сети
map-assist-hint-cable-extra = { $count ->
    [one] Запитает ещё { $count } прибор
    [few] Запитает ещё { $count } прибора
   *[other] Запитает ещё { $count } приборов
}
map-assist-hint-cable-reach = { $reach ->
    [one] Достаёт на { $reach } клетку
    [few] Достаёт на { $reach } клетки
   *[other] Достаёт на { $reach } клеток
}
map-assist-hint-start-generator = Начинать надо под генератором
map-assist-hint-start-substation = Начинать надо под подстанцией
map-assist-hint-start-apc = Начинать надо под ЛКП
map-assist-hint-gap = До сети не дотянуть: между ними нет пола
map-assist-hint-net-far = { $count ->
    [one] До сети { $count } клетка
    [few] До сети { $count } клетки
   *[other] До сети { $count } клеток
}
map-assist-hint-apc-good = Кабель СВ под током есть
map-assist-hint-apc-dead = Кабель СВ есть, но без тока
map-assist-hint-apc-lost = Кабеля СВ под током нигде нет
map-assist-hint-apc-far = { $count ->
    [one] До кабеля СВ { $count } клетка
    [few] До кабеля СВ { $count } клетки
   *[other] До кабеля СВ { $count } клеток
}
map-assist-hint-hv-here = Кабель ВВ: есть
map-assist-hint-hv-none = Кабель ВВ: нет
map-assist-hint-mv-here = Кабель СВ: есть
map-assist-hint-mv-none = Кабель СВ: нет
map-assist-hint-hv-live = Вход ВВ: под током
map-assist-hint-hv-dead = Вход ВВ: нет тока
map-assist-hint-mv-live = Вход СВ: под током
map-assist-hint-mv-dead = Вход СВ: нет тока
map-assist-hint-lv-here = Выход НВ: есть
map-assist-hint-lv-none = Выход НВ: нет кабеля
map-assist-hint-fed = Питание будет, до кабеля { $distance } из { $reach }
map-assist-hint-fed-apc = Питание будет прямо от ЛКП
map-assist-hint-unfed = Без питания: до кабеля { $distance }, достаёт на { $reach }
map-assist-hint-no-live = Кабеля НВ под током нигде нет
map-assist-hint-firelock-good = Отсечёт комнату при утечке
map-assist-hint-firelock-there = Тут уже есть
map-assist-hint-firelock-bare = Ставят в дверной проём
map-assist-hint-wall-good = Закроет дыру в корпусе
map-assist-hint-wall-there = Тут уже стена
map-assist-hint-pipe-supply = Продолжает сеть подачи
map-assist-hint-pipe-exhaust = Продолжает сеть отвода
map-assist-hint-pipe-start = Начинать надо от порта с баллоном
map-assist-hint-port-good = Подключён к трубе, закрепи на нём баллон
map-assist-hint-port-bare = Поверни к трубе, сейчас он ни к чему не подключён
map-assist-hint-canister-good = Закрепи баллон на порту
map-assist-hint-canister-bare = Под ним нужен порт на трубе
map-assist-hint-duct-good = Труба подключена
map-assist-hint-duct-exhaust = Тут труба отвода, нужна подачи
map-assist-hint-duct-supply = Тут труба подачи, нужна отвода
map-assist-hint-duct-idle = Труба есть, но до баллона не доходит
map-assist-hint-duct-none = Подключённой трубы нигде нет
map-assist-hint-duct-turn = Труба рядом: поверни к ней или проверь слой
map-assist-hint-duct-far = { $count ->
    [one] До трубы { $count } клетка
    [few] До трубы { $count } клетки
   *[other] До трубы { $count } клеток
}
map-assist-hint-room-has = { $room }: уже есть
map-assist-hint-room-lacks = { $room }: ещё нет
map-assist-hint-outside = Клетка вне комнат
map-assist-hint-hole = Дыра в корпусе
map-assist-hint-hole-leak = Через неё уходит воздух
map-assist-hint-leak = Утечка в космос
map-assist-hint-dark = Сюда ток не достаёт
map-assist-hint-device = Прибор
map-assist-hint-generator = Генератор, { $power } кВт
map-assist-hint-generator-good = Стоит на кабеле ВВ
map-assist-hint-generator-bare = Под ним нужен кабель ВВ
map-assist-hint-substation = Подстанция
map-assist-hint-apc = ЛКП: { $room }
map-assist-hint-powered = Питание есть, { $watts } Вт
map-assist-hint-powerless = Питание не нужно
map-assist-hint-unpowered = Питания нет
map-assist-hint-unpowered-far = Питания нет, до кабеля { $distance } из { $reach }
map-assist-hint-vent-good = Труба подачи: подключена
map-assist-hint-vent-bare = Труба подачи: нет связи с баллоном
map-assist-hint-scrubber-good = Труба отвода: подключена
map-assist-hint-scrubber-bare = Труба отвода: нет связи с баллоном
map-assist-hint-alarm-good = Привязана к приборам комнаты
map-assist-hint-alarm-bare = Ни к чему не привязана
