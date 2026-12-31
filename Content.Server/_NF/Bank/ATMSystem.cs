/*
 * New Frontiers - This file is licensed under AGPLv3
 * Copyright (c) 2024 New Frontiers Contributors
 * See AGPLv3.txt for details.
 */
using Content.Server._Mono.MonoCoins;
using Content.Server.Popups;
using Content.Server.Stack;
using Content.Shared._NF.Bank.BUI;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Bank.Events;
using Content.Shared.Coordinates;
using Content.Shared.Stacks;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Content.Server.Administration.Logs;
using Content.Shared._Mono.CCVar; // Mono
using Content.Shared.Database;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration; // Mono

namespace Content.Server._NF.Bank;

public sealed partial class BankSystem
{
    [Dependency] private IConfigurationManager _cfg = default!; // Mono
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private StackSystem _stackSystem = default!;
    [Dependency] private UserInterfaceSystem _uiSystem = default!;
    [Dependency] private SharedContainerSystem _containerSystem = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;

    private void InitializeATM()
    {
        SubscribeLocalEvent<BankATMComponent, BankWithdrawMessage>(OnWithdraw);
        SubscribeLocalEvent<BankATMComponent, BankDepositMessage>(OnDeposit);
        SubscribeLocalEvent<BankATMComponent, BoundUIOpenedEvent>(OnATMUIOpen);
        SubscribeLocalEvent<BankATMComponent, EntInsertedIntoContainerMessage>(OnCashSlotChanged);
        SubscribeLocalEvent<BankATMComponent, EntRemovedFromContainerMessage>(OnCashSlotChanged);
    }

    private void OnWithdraw(EntityUid uid, BankATMComponent component, BankWithdrawMessage args)
    {
        if (args.Actor is not { Valid : true } player)
            return;

        // to keep the window stateful
        GetInsertedCashAmount((uid, component), out var deposit); // LuaM
        var room = GetRoom((uid, component)); // LuaM

        var state = new BankATMMenuInterfaceState(0, 0, false, GetNetDeposit(component, deposit), room); // LuaM

        // check for a bank account
        if (!TryComp<BankAccountComponent>(player, out var bank))
        {
            _log.Info($"{player} has no bank account");
            ConsolePopup(player, Loc.GetString("bank-atm-menu-no-bank"));
            PlayDenySound(uid, component);
            _uiSystem.SetUiState(uid, args.UiKey, state);
            return;
        }

        state.Balance = bank.Balance;
        state.Savings = GetEntSavings(player);

        // check for sufficient funds
        if (bank.Balance < args.Amount)
        {
            ConsolePopup(args.Actor, Loc.GetString("bank-insufficient-funds"));
            PlayDenySound(uid, component);
            _uiSystem.SetUiState(uid, args.UiKey, state);
            return;
        }

        state.Enabled = true;

        // LuaM-start
        if (GetRoomDenial(room, args.Amount) is { } denial)
        {
            ConsolePopup(args.Actor, denial);
            PlayDenySound(uid, component);
            _uiSystem.SetUiState(uid, args.UiKey, state);
            return;
        }
        // LuaM-end

        // try to actually withdraw from the bank. Validation happens on the banking system but we still indicate error.
        if (!TryBankWithdraw(player, args.Amount))
        {
            ConsolePopup(args.Actor, Loc.GetString("bank-atm-menu-transaction-denied"));
            PlayDenySound(uid, component);
            _uiSystem.SetUiState(uid, args.UiKey, state);
            return;
        }

        state.Balance = bank.Balance;

        ConsolePopup(args.Actor, Loc.GetString("bank-atm-menu-withdraw-successful"));
        PlayConfirmSound(uid, component);
        _adminLogger.Add(LogType.ATMUsage, LogImpact.Low, $"{ToPrettyString(player):actor} withdrew {args.Amount} from {ToPrettyString(uid)}");

        //spawn the cash stack of whatever cash type the ATM is configured to.
        // LuaM-start
        var left = FillCells((uid, component), args.Amount);
        if (left > 0 && TryBankDeposit(player, left, false))
            state.Balance = bank.Balance;
        GetInsertedCashAmount((uid, component), out deposit);
        state.Deposit = GetNetDeposit(component, deposit);
        state.Room = GetRoom((uid, component));
        // LuaM-end

        _uiSystem.SetUiState(uid, args.UiKey, state);
    }

    private void OnDeposit(EntityUid uid, BankATMComponent component, BankDepositMessage args)
    {
        if (args.Actor is not { Valid: true } player)
            return;

        // LuaM-start
        if (component.WithdrawOnly)
        {
            ConsolePopup(args.Actor, Loc.GetString("bank-atm-menu-transaction-denied"));
            PlayDenySound(uid, component);
            return;
        }
        // LuaM-end

        // gets the money inside a cashslot of an ATM.
        // Dynamically knows what kind of cash to look for according to BankATMComponent
        GetInsertedCashAmount((uid, component), out var deposit); // LuaM

        var state = new BankATMMenuInterfaceState(0, 0, false, GetNetDeposit(component, deposit), GetRoom((uid, component))); // LuaM

        // make sure the user actually has a bank
        if (!TryComp<BankAccountComponent>(player, out var bank))
        {
            _log.Info($"{player} has no bank account");
            ConsolePopup(args.Actor, Loc.GetString("bank-atm-menu-no-bank"));
            PlayDenySound(uid, component);
            _uiSystem.SetUiState(uid, args.UiKey, state);
            return;
        }

        state.Balance = bank.Balance;
        if (_playerManager.TryGetSessionByEntity(player, out var session))
            state.Savings = _coins.GetMonoCoinsBalance(session.UserId) ?? 0;

        // validating the cash slot was setup correctly in the yaml
        if (component.CashSlot.ContainerSlot is not BaseContainer cashSlot)
        {
            _log.Info($"ATM has no cash slot");
            ConsolePopup(args.Actor, Loc.GetString("bank-atm-menu-no-bank"));
            PlayDenySound(uid, component);
            _uiSystem.SetUiState(uid, args.UiKey, state);
            return;
        }

        // LuaM-start
        if (deposit <= 0)
        {
            ConsolePopup(args.Actor, Loc.GetString(deposit < 0 ? "bank-atm-menu-wrong-cash" : "bank-atm-menu-empty-cell"));
            PlayDenySound(uid, component);
            _uiSystem.SetUiState(uid, args.UiKey, state);
            return;
        }
        // LuaM-end

        var originalDeposit = deposit;
        deposit -= GetLoss(component, originalDeposit); // LuaM
        var taxes = new List<(SectorBankAccount Account, int Tax)>(); // LuaM
        foreach (var (account, taxCoeff) in component.TaxAccounts)
        {
            if (!float.IsFinite(taxCoeff) || taxCoeff <= 0.0f)
                continue;
            var tax = (int)Math.Floor(originalDeposit * taxCoeff);
            taxes.Add((account, tax)); // LuaM
            deposit -= tax; // Charge the user whether or not the deposit went through.
        }

        state.Enabled = true;

        // try to deposit the inserted cash into a player's bank acount. Validation happens on the banking system but we still indicate error.
        if (!TryBankDeposit(player, deposit))
        {
            ConsolePopup(args.Actor, Loc.GetString("bank-atm-menu-transaction-denied"));
            PlayDenySound(uid, component);
            _uiSystem.SetUiState(uid, args.UiKey, state);
            return;
        }

        // LuaM-start
        foreach (var (account, tax) in taxes)
        {
            TrySectorDeposit(account, tax, LedgerEntryType.AtmTax);
        }
        // LuaM-end

        ConsolePopup(args.Actor, Loc.GetString("bank-atm-menu-deposit-successful"));
        PlayConfirmSound(uid, component);
        _adminLogger.Add(LogType.ATMUsage, LogImpact.Low, $"{ToPrettyString(player):actor} deposited {deposit} into {ToPrettyString(uid)}");

        state.Deposit = 0;
        state.Balance = bank.Balance;
        if (session != null)
            state.Savings = _coins.GetMonoCoinsBalance(session.UserId) ?? 0;

        // yeet and delete the stack in the cash slot after success
        DrainCells((uid, component)); // LuaM
        state.Room = GetRoom((uid, component)); // LuaM
        _uiSystem.SetUiState(uid, args.UiKey, state);
        return;
    }

    private void OnCashSlotChanged(EntityUid uid, BankATMComponent component, ContainerModifiedMessage args)
    // LuaM-start
    {
        RefreshATM(uid, component);
    }

    private void RefreshATM(EntityUid uid, BankATMComponent component)
    // LuaM-end
    {
        if (!TryComp<ActivatableUIComponent>(uid, out var uiComp) || uiComp.Key is null)
            return;

        var uiUsers = _uiSystem.GetActors(uid, uiComp.Key);
        GetInsertedCashAmount((uid, component), out var deposit); // LuaM
        var room = GetRoom((uid, component)); // LuaM

        foreach (var user in uiUsers)
        {
            if (user is not { Valid: true } player)
                continue;

            if (!TryComp<BankAccountComponent>(player, out var bank))
                continue;

            var state = new BankATMMenuInterfaceState(bank.Balance, 0, true, GetNetDeposit(component, deposit), room); // LuaM
            state.Savings = GetEntSavings(player);

            _uiSystem.SetUiState(uid, uiComp.Key, state);
        }
    }

    private void OnATMUIOpen(EntityUid uid, BankATMComponent component, BoundUIOpenedEvent args)
    {
        var player = args.Actor;

        GetInsertedCashAmount((uid, component), out var deposit); // LuaM

        var state = new BankATMMenuInterfaceState(0, 0, false, GetNetDeposit(component, deposit), GetRoom((uid, component))); // LuaM

        if (!TryComp<BankAccountComponent>(player, out var bank))
        {
            _log.Info($"{player} has no bank account");
            _uiSystem.SetUiState(uid, args.UiKey, state);
            return;
        }

        state.Balance = bank.Balance;
        state.Savings = GetEntSavings(player);

        state.Enabled = true;
        _uiSystem.SetUiState(uid, args.UiKey, state);
    }

    private void GetInsertedCashAmount(Entity<BankATMComponent> atm, out int amount) // LuaM
    {
        var component = atm.Comp; // LuaM
        amount = GetPadCharge(atm); // LuaM
        var cashEntity = component.CashSlot.ContainerSlot?.ContainedEntity;
        // Nothing inserted: amount should be 0.
        if (cashEntity is null)
            return;

        // Invalid item inserted (doubloons, FMC, telecrystals...): amount should be negative (to denote an error)
        if (!TryComp<StackComponent>(cashEntity, out var cashStack) ||
            cashStack.StackTypeId != component.CashType)
        {
            amount = -1;
            return;
        }

        // Valid amount: output the stack's value.
        amount = (int) Math.Min((long) amount + cashStack.Count, int.MaxValue); // LuaM
        return;
    }

    private void PlayDenySound(EntityUid uid, BankATMComponent component)
    {
        _audio.PlayPvs(component.ErrorSound, uid);
    }

    private void PlayConfirmSound(EntityUid uid, BankATMComponent component)
    {
        _audio.PlayPvs(component.ConfirmSound, uid);
    }

    private void ConsolePopup(EntityUid actor, string text)
    {
        if (actor is { Valid: true } player)
            _popup.PopupEntity(text, player);
    }

    private long GetEntSavings(EntityUid uid)
    {
        if (_playerManager.TryGetSessionByEntity(uid, out var session))
            return _coins.GetMonoCoinsBalance(session.UserId) ?? 0;
        return 0;
    }
}
