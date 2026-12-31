reagent-name-technovoid-antivirin = antivirin
reagent-desc-technovoid-antivirin = Treats viruses: flu, fevers, anything the analyzer calls a virus. A full course takes about nine units.
reagent-name-technovoid-spaceacillin = spaceacillin
reagent-desc-technovoid-spaceacillin = Treats bacteria: food poisoning, sepsis, rust fever. Useless against viruses.
reagent-name-technovoid-mycolysin = mycolysin
reagent-desc-technovoid-mycolysin = Treats fungus. Sprayed, it washes off mycelium and ink vine and cleans contagious items.
reagent-name-technovoid-staticin = staticin
reagent-desc-technovoid-staticin = Damps static in the body and on the hull. The only thing that works on cyborg illnesses.
reagent-name-technovoid-immurin = immurin
reagent-desc-technovoid-immurin = Pushes your own immunity: whatever passes by itself passes three times faster.
reagent-name-technovoid-rust-converter = rust converter
reagent-desc-technovoid-rust-converter = Spray it on rust and it turns back to metal. Do not drink it.
reagent-name-technovoid-ink = vine ink
reagent-desc-technovoid-ink = Thick black sludge from the inkwell. The stains never wash out.

reagent-effect-guidebook-technovoid-treat =
    { $chance ->
        [1] Treats
       *[other] treat
    } illnesses of the "{ $kind }" type
reagent-effect-guidebook-technovoid-boost =
    { $chance ->
        [1] Speeds up
       *[other] speed up
    } recovery threefold for illnesses that pass on their own
