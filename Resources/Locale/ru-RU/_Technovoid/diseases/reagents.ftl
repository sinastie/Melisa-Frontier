reagent-name-technovoid-antivirin = антивирин
reagent-desc-technovoid-antivirin = Лечит вирусы: грипп, лихорадки, всё, что анализатор подписал словом "вирус". Полный курс около девяти единиц.
reagent-name-technovoid-spaceacillin = спейсациллин
reagent-desc-technovoid-spaceacillin = Лечит бактерии: отравления, сепсис, ржавую лихорадку. На вирусы не действует.
reagent-name-technovoid-mycolysin = миколизин
reagent-desc-technovoid-mycolysin = Лечит грибок. Из распылителя смывает грибницу и чернильную лозу и чистит заразные вещи.
reagent-name-technovoid-staticin = глушин
reagent-desc-technovoid-staticin = Гасит помехи в теле и на обшивке. Единственное, что берёт болезни киберов.
reagent-name-technovoid-immurin = иммурин
reagent-desc-technovoid-immurin = Подгоняет собственный иммунитет: то, что проходит само, проходит втрое быстрее.
reagent-name-technovoid-rust-converter = преобразователь ржавчины
reagent-desc-technovoid-rust-converter = Распылить на ржу, и она превратится обратно в металл. Пить не стоит.
reagent-name-technovoid-ink = чернила лозы
reagent-desc-technovoid-ink = Густая чёрная жижа из чернильницы. Пятна не отстирываются.

reagent-effect-guidebook-technovoid-treat =
    { $chance ->
        [1] Лечит болезни
       *[other] могут лечить болезни
    } типа "{ $kind }"
reagent-effect-guidebook-technovoid-boost =
    { $chance ->
        [1] Втрое ускоряет
       *[other] могут втрое ускорить
    } выздоровление от болезней, которые проходят сами
