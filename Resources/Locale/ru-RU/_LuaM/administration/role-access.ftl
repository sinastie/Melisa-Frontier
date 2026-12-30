access-title = Выдача прав
access-close = Закрыть
access-find = Найти игрока
access-tab-online = На сервере { $count }
access-tab-all = Все { $count }
access-tab-rights = С правами { $count }
access-empty = Никого не нашлось. Здесь все, кто хоть раз заходил на сервер.
access-empty-here = Сейчас такого игрока здесь нет.
access-search-all = Поискать среди всех
access-pick = Выбери игрока слева, и здесь появятся роли. Роль даётся сразу, перезаходить не нужно.
access-about = { $state }. Первый вход { $first }, наиграно { $played }.
access-now = Сейчас
access-note = Мапперы и админы увидят новую роль сразу
access-advanced = Точная настройка ролей
access-undo = Вернуть как было

access-place-lobby = в лобби
access-place-lab = в лабе
access-place-ghost = в раунде, наблюдатель
access-place-round = в раунде
access-place-job = в раунде, { $job }
access-place-offline = последний вход { $when }
access-when-today = сегодня в { $time }
access-when-yesterday = вчера в { $time }
access-when-date = { $month ->
    [1] { $day } января
    [2] { $day } февраля
    [3] { $day } марта
    [4] { $day } апреля
    [5] { $day } мая
    [6] { $day } июня
    [7] { $day } июля
    [8] { $day } августа
    [9] { $day } сентября
    [10] { $day } октября
    [11] { $day } ноября
   *[12] { $day } декабря
}
access-played-hours = { $count } ч
access-played-minutes = { $count } мин

access-role-player = Игрок
access-role-player-hint = Обычный игрок, без прав
access-role-mapper = Маппер
access-role-mapper-hint = Строит в лабе, в раунд не вмешивается
access-role-moderator = Модератор
access-role-moderator-hint = Жалобы, логи, кики и баны
access-role-admin = Админ
access-role-admin-hint = Всё от модератора, плюс спавн и события
access-role-host = Хост
access-role-host-hint = Может всё, даже менять права
access-role-custom = Особая
access-host-sure = Хост сможет снять права с кого угодно. Нажми ещё раз, если точно
access-lock-founder = Создатель сервера. Ранг Хост закреплён навсегда, снять его здесь нельзя.
access-lock-self = Это ты. Свои права здесь не меняются, чтобы случайно их не потерять.
access-custom = Права этого человека настроены вручную. Если выбрать роль, она их заменит.
access-pause = Права на паузе
access-pause-hint = Роль остаётся, но ничего не работает, пока не выключишь
access-paused-mark = { $role }, пауза

access-can = { $role } может
access-cannot = Не может
access-can-nothing = Просто играть
access-cannot-nothing = Для Хоста запретов нет
access-ability-0 = Строить на своих картах в лабе
access-ability-1 = Отвечать на жалобы игроков
access-ability-2 = Смотреть логи и заметки
access-ability-3 = Кикать и банить
access-ability-4 = Спавнить вещи и существ
access-ability-5 = Менять раунд и события
access-ability-6 = Выдавать права другим
access-ability-7 = Настраивать сервер

access-done-role = { $name }: теперь { $role }
access-done-none = { $name }: права сняты
access-done-paused = { $name }: права на паузе
access-done-resumed = { $name }: права снова работают
access-done-undo = { $name }: всё как было
access-refused = Не получилось: на это нужны права выше или этого игрока менять нельзя
