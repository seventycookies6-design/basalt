using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;


public partial class SettingsViewModel
{
    // ------------------------------------------------------------- licensing

    private string _licenseKeyInput;
    public string LicenseKeyInput
    {
        get => _licenseKeyInput;
        set
        {
            if (!Set(ref _licenseKeyInput, value)) return;
            // The devices on show belong to the key that was refused. A
            // different key in the field is a different license.
            if (IsDeviceRescue && !string.Equals((value ?? "").Trim(), _rescueKey, StringComparison.OrdinalIgnoreCase))
                EndDeviceRescue();
        }
    }

    private string _licenseEmailInput;
    public string LicenseEmailInput { get => _licenseEmailInput; set => Set(ref _licenseEmailInput, value); }

    /// <summary>Basalt has been bought and activated here.</summary>
    public bool IsPro => _main.IsPro;
    public bool IsNotPro => !_main.IsPro;

    /// <summary>Bought, or inside the free trial.</summary>
    public bool HasAccess => _main.HasAccess;

    /// <summary>Inside the free trial, licence not yet bought (UI-SPEC.md A3:
    /// gates the big "days left" number so it only shows while it's true).</summary>
    public bool IsTrial => _main.IsTrial;

    /// <summary>Days left in the free trial, for the big tabular number next
    /// to the licence status (UI-SPEC.md A3, matching the app-pages sketch's
    /// "05 days left" treatment).</summary>
    public int TrialDaysLeft => _main.TrialDaysLeft;

    private string _licenseStatusText = "";
    /// <summary>The line the automation suite asserts on. Contains "Licence active" once bought.</summary>
    public string LicenseStatusText { get => _licenseStatusText; private set => Set(ref _licenseStatusText, value); }

    private string _licenseDetailText = "";
    public string LicenseDetailText { get => _licenseDetailText; private set => Set(ref _licenseDetailText, value); }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

    private async Task ActivateAsync()
    {
        if (IsBusy) return;
        var keyInput = LicenseKeyInput;
        var emailInput = LicenseEmailInput;

        // Nothing typed is not a server problem, so it never reaches the
        // "couldn't reach the server" wording below.
        if (string.IsNullOrWhiteSpace(keyInput) && string.IsNullOrWhiteSpace(emailInput))
        {
            LicenseStatusText = "Not activated";
            LicenseDetailText = "Enter your license key, or the email you paid with.";
            return;
        }

        IsBusy = true;
        // The licence server may be a sleeping Render free instance — the
        // first request after idle can take up to a minute. Roadmap 5.2:
        // start with the honest "contacting" copy; ValidateAsync's progress
        // callback swaps it for the "waking up" message once the wait has
        // gone on long enough to say so (LicenseWaitCopy.MessageFor).
        LicenseStatusText = LicenseWaitCopy.MessageFor(0);
        LicenseDetailText = "";

        // Progress<T> posts to the UI thread, so a report made just before the
        // answer arrived can land after it; once the answer is in, ignore it.
        var answered = false;
        var progress = new Progress<string>(message =>
        {
            if (!answered) LicenseStatusText = message;
        });

        try
        {
            var result = await _license.ValidateAsync(keyInput, emailInput, _main.Settings, progress);
            answered = true;

            if (result.IsPro)
            {
                EndDeviceRescue();
                LicenseKeyInput = _main.Settings.LicenseKey;
                LicenseEmailInput = _main.Settings.LicenseEmail;
                _main.OnTierChanged();
                RefreshLicenseStatus();
                _main.Toast("Basalt activated. Thanks for buying it.");
            }
            else if (LicenseWaitCopy.IsTransportFailure(result.Definitive))
            {
                // A timeout or dropped connection is not a verdict on the key —
                // never word it like a rejection (Roadmap 5.2).
                LicenseStatusText = "Couldn't reach the license server";
                LicenseDetailText = result.Message;
            }
            else if (result.Status == "device_limit_reached")
            {
                // Roadmap 5.7: show the cap right where it blocked the user,
                // with the list to act on inline, instead of just an error.
                //
                // Nothing is stored for this license yet (the key is saved
                // only once activation succeeds), so the key just typed is
                // kept in memory for this attempt: it is what lists the
                // devices, releases one, and then finishes activating without
                // being typed again. It is never written to settings here.
                LicenseStatusText = "Not activated";
                var limit = _main.Settings.DeviceLimit > 0 ? _main.Settings.DeviceLimit : 3;
                var typedKey = (keyInput ?? "").Trim();
                if (typedKey.Length == 0)
                {
                    // Activated by email: an email address alone must never
                    // list or release devices, so the key is asked for.
                    EndDeviceRescue();
                    LicenseDetailText = $"This license is on {limit} devices. Enter its license key, "
                        + "from your receipt email, to see them and release one.";
                }
                else
                {
                    _rescueKey = typedKey;
                    IsDeviceRescue = true;
                    LicenseDetailText = $"This license is on {limit} devices. Release one to activate here.";
                    IsBusy = false;
                    await LoadDevicesAsync(force: true);
                    IsDevicesExpanded = true;
                }
            }
            else
            {
                LicenseStatusText = "Not activated";
                LicenseDetailText = result.Message;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task DeactivateAsync()
    {
        if (!Views.ConfirmDeleteDialog.Ask(
                "Deactivate Basalt on this PC? Its seat is released so another device can use it. "
                + "You can activate here again later with your license key.",
                "Deactivate"))
            return;

        IsBusy = true;
        // Releasing the seat rides the same ladder as activating: the server
        // sleeps and takes about a minute to wake, so say what is happening.
        LicenseStatusText = LicenseWaitCopy.MessageFor(0);
        LicenseDetailText = "";

        var answered = false;
        var progress = new Progress<string>(message =>
        {
            if (!answered) LicenseStatusText = message;
        });

        try
        {
            var result = await _license.DeactivateAsync(
                _main.Settings, progress, keepLicenseIfSeatNotReleased: true);
            answered = true;

            if (!result.Deactivated)
            {
                // The seat is still held, so the license stays: wiping it here
                // would leave a seat nobody on this PC could give back.
                RefreshLicenseStatus();
                LicenseStatusText = "Still active on this PC";
                LicenseDetailText = LicenseWaitCopy.SeatNotReleasedMessage;
                return;
            }

            LicenseKeyInput = "";
            LicenseEmailInput = "";
            _main.OnTierChanged();
            RefreshLicenseStatus();
            _main.Toast(LicenseWaitCopy.DeactivatedMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private string _deviceText = "";
    public string DeviceText { get => _deviceText; private set => Set(ref _deviceText, value); }

    public void RefreshLicenseStatus()
    {
        var settings = _main.Settings;

        if (_main.IsPro)
        {
            LicenseStatusText = "License active";
            var checkedAt = settings.LicenseCheckedUtc?.ToLocalTime();
            LicenseDetailText =
                (string.IsNullOrWhiteSpace(settings.LicenseEmail)
                    ? "Basalt is yours — every feature, for good."
                    : $"Bought by {settings.LicenseEmail}. Every feature, for good.")
                + (checkedAt is null ? "" : $" Last verified {TimeText.DateAndTime(checkedAt.Value)}.");

            // Shown while things are fine, not only once someone is locked out —
            // a seat limit discovered at the moment it blocks you feels arbitrary.
            DeviceText = settings.DeviceLimit > 0
                ? $"Active on {settings.DeviceCount} of {settings.DeviceLimit} devices. "
                  + "Deactivating here frees this one for another device."
                : "";
        }
        else if (_main.IsTrial)
        {
            var days = _main.TrialDaysLeft;
            // #434: the trial is stated once on the license card, here. The
            // big "07 days left" number that repeated it is gone, and the
            // price is on the card's one Buy button.
            LicenseStatusText = $"Free trial, {days} day{(days == 1 ? "" : "s")} left";
            LicenseDetailText = "Everything is unlocked during the trial. Basalt is a one-time "
                                + "purchase, not a subscription.";
            DeviceText = "";
        }
        else
        {
            // The lock screen covers Settings now and shows this detail line
            // under its key field, so it stays empty until an activation
            // answers: the lock screen's own paragraph says the rest (#434).
            LicenseStatusText = "Free trial ended";
            LicenseDetailText = "";
            DeviceText = "";
        }

        Raise(nameof(IsPro));
        Raise(nameof(IsNotPro));
        Raise(nameof(HasAccess));
        Raise(nameof(HasDeviceInfo));
        Raise(nameof(ShowDevices));
        Raise(nameof(IsTrial));
        Raise(nameof(TrialDaysLeft));
    }

    public bool HasDeviceInfo => !string.IsNullOrEmpty(DeviceText);

    // ------------------------------------- device-cap rescue (overhaul 10a)

    /// <summary>
    /// The license key typed in an activation that was refused because every
    /// seat is taken. Memory only, for that attempt: never saved, cleared when
    /// activation succeeds or the key field changes.
    /// </summary>
    private string _rescueKey = "";

    private bool _isDeviceRescue;
    /// <summary>
    /// Activation was refused at the device limit and the refused license's
    /// devices are on show so one can be released, here and on the trial-ended
    /// lock screen.
    /// </summary>
    public bool IsDeviceRescue
    {
        get => _isDeviceRescue;
        private set
        {
            if (Set(ref _isDeviceRescue, value)) Raise(nameof(ShowDevices));
        }
    }

    /// <summary>The devices list has a license to list: the one activated
    /// here, or the one whose activation was just refused for the cap.</summary>
    public bool ShowDevices => IsPro || IsDeviceRescue;

    private void EndDeviceRescue()
    {
        if (!IsDeviceRescue && _rescueKey.Length == 0) return;
        _rescueKey = "";
        IsDeviceRescue = false;
        // That list was another license's, or is out of date now that this PC
        // has a seat: drop it, and let the next expand fetch a fresh one.
        _devicesGeneration++;
        IsLoadingDevices = false;
        Devices.Clear();
        DevicesStatusText = "";
        _devicesLoadedOnce = false;
        IsDevicesExpanded = false;
    }

    // -------------------------------------------- devices (Roadmap 5.7)

    public ObservableCollection<DeviceRowViewModel> Devices { get; } = new();

    private bool _isDevicesExpanded;
    /// <summary>Card state, not a toggle for the list — collapsing does not
    /// clear what was already loaded, so re-expanding is instant.</summary>
    public bool IsDevicesExpanded { get => _isDevicesExpanded; private set => Set(ref _isDevicesExpanded, value); }

    private bool _isLoadingDevices;
    public bool IsLoadingDevices { get => _isLoadingDevices; private set => Set(ref _isLoadingDevices, value); }

    private string _devicesStatusText = "";
    public string DevicesStatusText { get => _devicesStatusText; private set => Set(ref _devicesStatusText, value); }

    private bool _devicesLoadedOnce;

    /// <summary>
    /// Bumped by every list fetch and every release. A response is applied only
    /// if nothing newer started while it was in flight, so a slow Refresh that
    /// lands after a Release and its reload cannot bring the released device
    /// back (#290).
    /// </summary>
    private int _devicesGeneration;

    /// <summary>
    /// Roadmap 5.7: the list is fetched only when the card is expanded (the
    /// first time) or the Refresh button is pressed — never on a timer or in
    /// the background. Collapsing and re-expanding does not re-fetch.
    /// </summary>
    private async Task ToggleDevicesAsync()
    {
        IsDevicesExpanded = !IsDevicesExpanded;
        if (IsDevicesExpanded && !_devicesLoadedOnce)
        {
            await LoadDevicesAsync(force: false);
        }
    }

    private async Task LoadDevicesAsync(bool force)
    {
        if (!force && _devicesLoadedOnce) return;

        var generation = ++_devicesGeneration;
        IsLoadingDevices = true;
        DevicesStatusText = "";
        try
        {
            var rescue = IsDeviceRescue;
            var result = await _license.ListDevicesAsync(_main.Settings, rescue ? _rescueKey : null);
            if (generation != _devicesGeneration) return;
            _devicesLoadedOnce = true;

            Devices.Clear();
            if (!result.Ok)
            {
                DevicesStatusText = result.Error ?? "Couldn't load your devices.";
                return;
            }

            foreach (var device in result.Devices)
                Devices.Add(new DeviceRowViewModel(device));

            // The card already shows count/limit while things are fine
            // (DeviceText above); keep it in step with what was just fetched.
            // Routed through LicenseService.SaveDeviceCounts (its
            // MutateAndSave) rather than written directly here — #202.
            _license.SaveDeviceCounts(_main.Settings, result.DeviceCount, result.DeviceLimit);
            // Not while rescuing: the card is showing why activation was
            // refused, and a refresh would replace that with the trial line.
            if (!rescue) RefreshLicenseStatus();
        }
        finally
        {
            if (generation == _devicesGeneration) IsLoadingDevices = false;
        }
    }

    private async Task ReleaseDeviceAsync(DeviceRowViewModel? device)
    {
        if (device is null || !device.CanRelease) return;

        // Any list already in flight was asked for before this release, so it
        // may still contain the device: let it go stale.
        _devicesGeneration++;
        IsLoadingDevices = false;
        device.IsReleasing = true;
        try
        {
            var rescueKey = IsDeviceRescue ? _rescueKey : null;
            var ok = await _license.ReleaseDeviceAsync(_main.Settings, device.DeviceToken, rescueKey);
            if (ok && rescueKey is not null)
            {
                // The seat this PC was refused is free now: finish the
                // activation with the key from that attempt, so nothing has
                // to be typed again. (The field still holds that key: editing
                // it to anything else ends the rescue.)
                Devices.Remove(device);
                LicenseKeyInput = rescueKey;
                await ActivateAsync();
            }
            else if (ok)
            {
                Devices.Remove(device);
                _main.Toast($"Released {device.Name}. That seat is free for another device.");
                await LoadDevicesAsync(force: true);
            }
            else
            {
                device.IsConfirmingRelease = false;
                DevicesStatusText = "Couldn't release that device. Try again.";
            }
        }
        finally
        {
            device.IsReleasing = false;
        }
    }
}
