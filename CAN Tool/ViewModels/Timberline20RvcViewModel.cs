using CAN_Tool.Libs;
using CommunityToolkit.Mvvm.ComponentModel;
using RVC;
using ScottPlot.Drawing.Colormaps;
using ScottPlot.MarkerShapes;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.Eventing.Reader;
using System.Linq;
using System.Security.Policy;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;

namespace CAN_Tool.ViewModels
{
    public enum zoneState_t { Off, Heat, Fan }

    public enum heaterIcon { Idle, Blowing, Ignition, Lit }

    public enum zoneType_t { Disconnected, Furnace, Defrosting, Radiator }

    public class ZoneHandler : ObservableObject
    {
        public ZoneHandler()
        {

        }

        public ZoneHandler(int zoneNumber)
        {
            this.zoneNumber = zoneNumber;
        }

        private readonly int zoneNumber;

        public int ZoneNumber => zoneNumber;
        private int tempSetpointDay = 22;
        public int TempSetpointDay { set => SetProperty(ref tempSetpointDay, value); get => tempSetpointDay; }

        private int tempSetpointNight = 20;
        public int TempSetpointNight { set => SetProperty(ref tempSetpointNight, value); get => tempSetpointNight; }

        private int tempSetpointCurrent = 20;
        public int TempSetpointCurrent { set => SetProperty(ref tempSetpointCurrent, value); get => tempSetpointCurrent; }

        private int currentTemperature = 0;
        public int CurrentTemperature { set => SetProperty(ref currentTemperature, value); get => currentTemperature; }

        private zoneType_t connected = zoneType_t.Disconnected;
        public zoneType_t Connected { set => SetProperty(ref connected, value); get => connected; }

        private zoneState_t state = zoneState_t.Off;
        public zoneState_t State { set => SetProperty(ref state, value); get => state; }

        private bool manualMode = false;
        public bool ManualMode { set => SetProperty(ref manualMode, value); get => manualMode; }

        private int manualPercent = 40;
        public int ManualPercent { set => SetProperty(ref manualPercent, value); get => manualPercent; }

        private int currentPwm = 50;
        public int CurrentPwm { set => SetProperty(ref currentPwm, value); get => currentPwm; }

        private bool broadcastTemperature;
        public bool BroadcastTemperature { set => SetProperty(ref broadcastTemperature, value); get => broadcastTemperature; }

        private bool selected;
        public bool Selected { set => SetProperty(ref selected, value); get => selected; }

        private int rvcTemperature = 30;
        public int RvcTemperature { set => SetProperty(ref rvcTemperature, value); get => rvcTemperature; }



    }


    public partial class Timberline20RvcViewModel : ObservableObject
    {
        private DispatcherTimer timer;

        public event EventHandler NeedToTransmit;

        public Timberline20RvcViewModel()
        {
            hcuVersion = new byte[4];
            heaterVersion = new byte[4];
            panelVersion = new byte[4];

            timer = new();
            timer.Interval = new TimeSpan(0, 0, 1);
            timer.Start();
            timer.Tick += TimerCallback;

            Zones.Add(new(0));
            Zones.Add(new(1));
            Zones.Add(new(2));
            Zones.Add(new(3));
            Zones.Add(new(4));

            SelectedZone = Zones[0];

            AuxTemp.Add(new());
            AuxTemp.Add(new());
            AuxTemp.Add(new());
            AuxTemp.Add(new());

            auxPumpOverride.AddNew();
            auxPumpOverride.AddNew();
            auxPumpOverride.AddNew();

            AuxPumpEstimatedTime.AddNew();
            AuxPumpEstimatedTime.AddNew();
            AuxPumpEstimatedTime.AddNew();

            AuxPumpStatus.AddNew();
            AuxPumpStatus.AddNew();
            AuxPumpStatus.AddNew();
        }

        public void ProcessMesage(RvcMessage msg)
        {
            var D = msg.Data;

            // Ответ на команду настроек (0xC1) - см. Timberline20RvcViewModel.Settings.cs
            if (ProcessSettingsAnswer(msg)) return;

            // Proprietary DGN: low byte of DGN encodes the device SA
            if (msg.Dgn == (uint)(0xEF00 + SaToRequest) || msg.Dgn == (uint)(0x1EF00 + SaToRequest))//new Style and old style prop messages
            {
                switch (D[0])
                {
                    case 0xA0:
                        if (D[1] != 0xFF) TankTemperature = D[1] - 40;
                        if (D[2] != 0xFF) HeaterTemperature = D[2] - 40;
                        if (D[3] != 0xFF) Zones[0].ManualPercent = (byte)(D[3] / 2);
                        if (D[4] != 0xFF) Zones[1].ManualPercent = (byte)(D[4] / 2);
                        if (D[5] != 0xFF) Zones[2].ManualPercent = (byte)(D[5] / 2);
                        if (D[6] != 0xFF) Zones[3].ManualPercent = (byte)(D[6] / 2);
                        if (D[7] != 0xFF) Zones[4].ManualPercent = (byte)(D[7] / 2);
                        break;
                    case 0xA1:
                        if (D[1] != 0xFF || D[2] != 0xFF || D[3] != 0xFF) SystemEstimatedTime = D[1] + D[2] * 256 + D[3] * 65536;
                        break;
                    case 0xA2:
                        if (D[1] != 0xFF || D[2] != 0xFF) Pump1EstimatedTime = D[1] + D[2] * 256;
                        if (D[3] != 0xFF || D[4] != 0xFF) Pump2EstimatedTime = D[3] + D[4] * 256;
                        if (D[5] != 0xFF || D[6] != 0xFF) HeaterPumpEstimatedTime = D[5] + D[6] * 256;
                        break;
                    case 0xA3:
                        if (D[1] != 0xFF || D[2] != 0xFF) AuxPumpEstimatedTime[0].Value = D[1] + D[2] * 256;
                        if (D[3] != 0xFF || D[4] != 0xFF) AuxPumpEstimatedTime[1].Value = D[3] + D[4] * 256;
                        if (D[5] != 0xFF || D[6] != 0xFF) AuxPumpEstimatedTime[2].Value = D[5] + D[6] * 256;
                        break;
                    case 0xA4:
                        if (D[1] != 0xFF || D[2] != 0xFF || D[3] != 0xFF) HeaterTotalMinutes = D[1] + D[2] * 256 + D[3] * 65536;
                        HeaterVersion = new byte[] { D[4], D[5], D[6], D[7] };
                        break;
                    case 0xA5:
                        PanelVersion = new byte[] { D[4], D[5], D[6], D[7] };
                        break;
                    case 0xA6:
                        HcuVersion = new byte[] { D[4], D[5], D[6], D[7] };
                        break;
                    case 0xA8:
                        if (D[1] != 0xFF)
                        {
                            if (D[1] < 1) SystemDuration = 1;
                            if (D[1] > 100) SystemDuration = 100;
                            SystemDuration = D[1];
                        }
                        if (D[2] != 0xFF)
                        {
                            if (D[2] < 2) PumpDuration = 2;
                            if (D[2] > 60) SystemDuration = 60;
                            PumpDuration = D[2];
                        }
                        if (D[3] != 0xFF)
                        {
                            EnginePreheatSetpoint = D[3] - 40;
                            if (EnginePreheatSetpoint < 0)  EnginePreheatSetpoint = 0;
                            if (EnginePreheatSetpoint > 80) EnginePreheatSetpoint = 80;
                        }
                        if (D[4] != 0xFF || D[5] != 255)
                        {
                            EnginePreheatDuration = D[4] + D[5] * 256;
                            if (EnginePreheatDuration < 10)   EnginePreheatDuration = 10;
                            if (EnginePreheatDuration > 1450) EnginePreheatDuration = 1450;
                        }
                        if ((D[6] & 3) != 3) EcoMode = (D[6] & 3) == 1;   // байт 6, биты 0-1: кнопка ЭКО (11b - нет данных, старая прошивка HCU)
                        {
                            int water = (D[6] >> 2) & 3;                   // биты 2-3: ручной разбор воды, 11b - режим выключен
                            ManualWaterAvailable = water != 3;
                            if (ManualWaterAvailable) ManualWater = water == 1;
                        }
                        break;
                    case 0xA9:
                        if ((D[1] & 3) != 3) DomesticWater = (D[1] & 3) != 0;
                        if (D[2] != 255) HeaterIconCode = (heaterIcon)D[1];
                        if (D[3] != 255) LiquidLevel = D[3];
                        if (D[4] + D[5] * 0x100 + D[6] * 0x10000 != 0xFFFFFF) EnginePreheatEstiamtedTime = D[4] + D[5] * 0x100 + D[6] * 0x10000;
                        break;
                    case 0xAA:
                        if (D[1] < 4) Zones[0].Connected = (zoneType_t)D[1];
                        if (D[2] < 4) Zones[1].Connected = (zoneType_t)D[2];
                        if (D[3] < 4) Zones[2].Connected = (zoneType_t)D[3];
                        if (D[4] < 4) Zones[3].Connected = (zoneType_t)D[4];
                        if (D[5] < 4) Zones[4].Connected = (zoneType_t)D[5];
                        break;
                }
                return;
            }

            // Address claiming simulator: intercept requests for occupied addresses
            int dgn = (int)msg.Dgn;
            if (dgn >= 0xEA00 && dgn <= 0xEAFF)
            {
                int targetAddr = dgn - 0xEA00;
                if (D[0] == 0 && D[1] == 0xEE && D[2] == 0 && occupiedAddresses.Contains(targetAddr))
                {
                    AddToClaimLog($"[{DateTime.Now:HH:mm:ss.fff}] ← Request SA={targetAddr} from SA={msg.SourceAdress}");
                    RespondWithAddressClaim(targetAddr);
                }
            }

            switch (msg.Dgn)
            {
                case 0x1FFF7://Water heater status
                    if (D[0] != 1) return;
                    if (D[1] != 255)
                    {
                        HeaterEnabled = (D[1] & 1) != 0;
                        ElementEnabled = (D[1] & 2) != 0;
                    }
                    break;

                case 0x1FE99://Water heater status 2
                    if (D[0] != 1) return;
                    if ((D[2] & 0xF) != 0xF)
                        EnginePreheatEnabled = (D[2] & 0xF) != 0;
                    if (((D[2] >> 4) & 3) != 3)
                        LiquidLevelWarning = (((D[2] >> 4) & 3) != 0);
                    if (((D[2] >> 6) & 3) != 3)
                        HotWaterPriority = (((D[2] >> 6) & 3) != 0);
                    break;

                case 0x1FE97://Pump status
                    var newStatus = pumpStatus_t.off;
                    var overriden = false;
                    if (D[0] > 8) return;
                    if ((D[1] & 0xF) != 0xF)
                        switch (D[1] & 0xf)
                        {
                            case 0: newStatus = pumpStatus_t.off; break;
                            case 1: newStatus = pumpStatus_t.on; break;
                            case 5: newStatus = pumpStatus_t.overriden; overriden = true; break;
                            default: throw new ArgumentException("Wrong pump status");
                        }
                    switch (D[0])
                    {
                        case 1: Pump1Override = overriden; WaterPump1Status = newStatus; break;
                        case 2: Pump2Override = overriden; WaterPump2Status = newStatus; break;
                        case 5: HeaterPumpOverride = overriden; HeaterPumpStatus = newStatus; break;
                        case 6: AuxPumpOverride[0].Value = overriden; auxPumpStatus[0].Value = newStatus; break;
                        case 7: AuxPumpOverride[1].Value = overriden; auxPumpStatus[1].Value = newStatus; break;
                        case 8: AuxPumpOverride[2].Value = overriden; auxPumpStatus[2].Value = newStatus; break;
                    }
                    break;

                case 0x1FFE4://Furnace status
                    if (D[0] > 5) return;
                    if ((D[1] & 3) != 3)
                        Zones[D[0] - 1].ManualMode = (D[1] & 3) != 0;
                    if (D[2] != 0xFF)
                        Zones[D[0] - 1].CurrentPwm = D[2] / 2;
                    break;
                case 0x1FFE2://Thermostat status 1
                    if (D[0] > 5) return;
                    if ((D[1] & 0xF) != 0xF)
                    {
                        if ((D[1] & 0xF) == 0) Zones[D[0] - 1].State = zoneState_t.Off;
                        if ((D[1] & 0xF) == 2 || (D[1] & 0xF) == 3) Zones[D[0] - 1].State = zoneState_t.Heat;
                        if ((D[1] & 0xF) == 4) Zones[D[0] - 1].State = zoneState_t.Fan;
                    }

                    if (D[3] != 0xFF || D[4] != 0xFF) Zones[D[0] - 1].TempSetpointCurrent = (D[3] + D[4] * 256) / 32 - 273;
                    break;

                case 0x1FEF7://Thermostat schedule 1
                    if (D[0] > 5) return;
                    if (D[1] == 0)
                    {
                        if (D[2] < 24 && D[3] < 60)
                            NightStartMinutes = D[2] * 60 + D[3];
                        if (D[4] != 0xFF || D[5] != 0xFF) Zones[D[0] - 1].TempSetpointNight = (D[4] + D[5] * 256) / 32 - 273;
                    }
                    if (D[1] == 1)
                    {
                        if (D[2] < 24 && D[3] < 60)
                            DayStartMinutes = D[2] * 60 + D[3];
                        if (D[4] != 0xFF || D[5] != 0xFF) Zones[D[0] - 1].TempSetpointDay = (D[4] + D[5] * 256) / 32 - 273;
                    }
                    break;

                case 0x1FF9C://Ambient temperature
                    if (D[0] > 10) return;
                    if (D[1] != 0xFF || D[2] != 0xFF)
                        if (D[0] < 6)
                            Zones[D[0] - 1].CurrentTemperature = (D[1] + D[2] * 256) / 32 - 273;
                        else if (D[0] == 6)
                            OutsideTemperature = (D[1] + D[2] * 256) / 32 - 273;
                        else if (D[0] > 6 && D[0] < 11)
                            AuxTemp[D[0] - 7].Value = (float)((D[1] + D[2] * 256) / 32.0 - 273);
                    break;
                case 0x1FEFC: //Underfloor heating
                    if (D[0] > 1) return;
                    if (((D[1] >> 2) & 3) != 3)
                        UnderfloorHeatingEnabled = ((D[1] >> 2) & 3) != 0;
                    if (((D[1] >> 4) & 3) != 3)
                        UnderfloorPumpState = ((D[1] >> 4) & 3) != 0;
                    if (D[2] != 255 || D[3] != 255)
                        UnderfloorCurrentTemp = (D[2] + D[3] * 256) / 32 - 273;
                    if (D[4] != 255 || D[5] != 255)
                        UnderfloorSetpoint = (D[4] + D[5] * 256) / 32 - 273;
                    if (D[6] != 255)
                    {
                        UnderfloorHysteresis = (D[6] / 10);
                        if (UnderfloorHysteresis < 2) UnderfloorHysteresis = 2;
                        if (UnderfloorHysteresis > 10) UnderfloorHysteresis = 10;
                    }

                    break;

                case 0x1FECA: // DM_RV diagnostic message
                    if (msg.SourceAdress == SaToRequest)
                    {
                        byte code = D[2]; // spnMsb = error code (0 = no faults)
                        if (code == 0)
                            faultLastSeen.Clear();
                        else
                            faultLastSeen[code] = DateTime.Now;
                        OnPropertyChanged(nameof(ActiveFaultCodes));
                        OnPropertyChanged(nameof(FaultCodesString));
                    }
                    break;

                case 0xEE00:
                case 0xEEFF:
                    AddToClaimLog($"[{DateTime.Now:HH:mm:ss.fff}] ← CLAIM {msg.Dgn:X4} SA={msg.SourceAdress} byte7=0x{D[7]:X2}");
                    if (D[7] == 0x80) // dynamic address capable = our HCU
                    {
                        if (occupiedAddresses.Contains(msg.SourceAdress))
                            RespondWithAddressClaim(msg.SourceAdress); // evict device from occupied address
                        else
                            SaToRequest = msg.SourceAdress; // device settled on a free address
                    }
                    break;

                case 0xECFF:
                    if (D[0] != 0x20) break;
                    MultipackInitiated = true;
                    for (int i = 0; i < 256; i++)
                        packReceivedFlags[i] = false;
                    multipackZeroBased = false;
                    MultipackLength = D[1] + D[2] * 256;
                    MultipackPacketCount = D[3];
                    MultipackPacketDgn = D[5] + D[6] * 0x100 + D[7] * 0x10000;
                    break;
                case 0xEBFF:
                    // RV-C numbers packets from 1, HCU firmware before 126.1.1.5 numbered them from 0
                    if (D[0] == 0) multipackZeroBased = true;
                    int packIndex = multipackZeroBased ? D[0] : D[0] - 1;
                    packReceivedFlags[packIndex] = true;
                    for (int i = 0; i < 7; i++)
                        multipackArray[packIndex * 7 + i] = D[1 + i];
                    if (packReceivedFlags.Take(MultipackPacketCount).All(x => x))
                    {
                        string str = Encoding.ASCII.GetString(multipackArray, 0, MultipackLength);
                        MultipackString = $"Last multipack: DGN:0x{multipackPacketDgn:X} {str} ";
                        MultipackInitiated = false;
                    }

                    break;
            }
        }

        public void ToggleHeater()
        {
            RvcMessage msg = new() { Dgn = 0x1FFF6 };
            msg.Data[0] = 1;
            msg.Data[1] = (byte)(0b11110000 + (!HeaterEnabled ? 1 : 0) + ((ElementEnabled ? 1 : 0) << 1));

            NeedToTransmit.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });

        }

        public void ToggleElement()
        {
            RvcMessage msg = new() { Dgn = 0x1FFF6 };
            msg.Data[0] = 1;
            msg.Data[1] = (byte)(0b11110000 + (HeaterEnabled ? 1 : 0) + ((!ElementEnabled ? 1 : 0) << 1));

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage()  });
        }

        public void ToggleUnderfloorHeating()
        {
            RvcMessage msg = new() { Dgn = 0x1FEFB };
            msg.Data[0] = 1;
            msg.Data[1] = (byte)(0b11110011 + ((UnderfloorHeatingEnabled ? 0 : 1) << 2));

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void SetUnderfloorSetpoint(float setpoint)
        {
            if (setpoint > 50) setpoint = 50;
            if (setpoint < 3) setpoint = 3;

            RvcMessage msg = new() { Dgn = 0x1FEFB };
            var temp = (ushort)((setpoint + 273) * 32);
            msg.Data[0] = 1;
            msg.Data[2] = (byte)(temp & 0xFF);
            msg.Data[3] = (byte)((temp >> 8) & 0xFF);

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void SetUnderfloorHysteresis(float hysteresis)
        {
            if (hysteresis < 2) hysteresis = 2;
            if (hysteresis > 10) hysteresis = 10;

            RvcMessage msg = new() { Dgn = 0x1FEFB };
            var temp = (byte)(hysteresis * 10);
            msg.Data[0] = 1;
            msg.Data[4] = temp;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void ToggleEnginePreheat()
        {
            RvcMessage msg = new() { Dgn = 0x1FE98 };
            msg.Data[0] = 1;
            msg.Data[1] = (byte)(0b11110000 + (EnginePreheatEnabled ? 0 : 1));

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void ToggleHeaterPumpOverride()
        {

            RvcMessage msg = new() { Dgn = 0x1FE96 };
            msg.Data[0] = 5;
            if (HeaterPumpOverride)
                msg.Data[1] = 0b11110000;
            else
                msg.Data[1] = 0b11110101;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void TogglePump1Override()
        {

            RvcMessage msg = new() { Dgn = 0x1FE96 };
            msg.Data[0] = 1;
            if (Pump1Override)
                msg.Data[1] = 0b11110000;
            else
                msg.Data[1] = 0b11110101;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void TogglePump2Override()
        {

            RvcMessage msg = new() { Dgn = 0x1FE96 };
            msg.Data[0] = 2;
            if (Pump2Override)
                msg.Data[1] = 0b11110000;
            else
                msg.Data[1] = 0b11110101;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }
        public void ToggleAuxPump1Override()
        {

            RvcMessage msg = new() { Dgn = 0x1FE96 };
            msg.Data[0] = 6;
            if (AuxPumpOverride[0].Value)
                msg.Data[1] = 0b11110000;
            else
                msg.Data[1] = 0b11110101;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void ToggleAuxPump2Override()
        {

            RvcMessage msg = new() { Dgn = 0x1FE96 };
            msg.Data[0] = 7;
            if (AuxPumpOverride[1].Value)
                msg.Data[1] = 0b11110000;
            else
                msg.Data[1] = 0b11110101;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void ToggleAuxPump3Override()
        {

            RvcMessage msg = new() { Dgn = 0x1FE96 };
            msg.Data[0] = 8;
            if (AuxPumpOverride[2].Value)
                msg.Data[1] = 0b11110000;
            else
                msg.Data[1] = 0b11110101;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void ToggleZoneState(int zone)
        {
            RvcMessage msg = new() { Dgn = 0x1FEF9 };
            msg.Data[0] = (byte)(1 + zone);

            switch (Zones[zone].State)
            {
                case zoneState_t.Off: msg.Data[1] = 0b11110010; break;
                case zoneState_t.Heat:
                    if (SelectedZone.Connected == zoneType_t.Furnace)
                        msg.Data[1] = 0b11110100;
                    else
                        msg.Data[1] = 0b11110000;
                    break;
                case zoneState_t.Fan: msg.Data[1] = 0b11110000; break;
            }



            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void ToggleFanManualMode(int zone)
        {
            RvcMessage msg = new() { Dgn = 0x1FFE3 };
            msg.Data[0] = (byte)(1 + zone);
            msg.Data[1] = (byte)(0b11111100 + (!Zones[zone].ManualMode ? 1 : 0));

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }


        public void SetFanManualSpeed(byte zone, byte speed)
        {
            RvcMessage msg = new() { Dgn = 0x1FFE3 };
            msg.Data[0] = (byte)(1 + zone);
            msg.Data[2] = (byte)(speed * 2);

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void SetDaySetpoint(int zone, int temp)
        {
            RvcMessage msg = new() { Dgn = 0x1FEF5 };
            msg.Data[0] = (byte)(1 + zone);
            msg.Data[1] = 1;
            var tmp = (ushort)((temp + 273) * 32);
            msg.Data[4] = (byte)(tmp & 0xFF);
            msg.Data[5] = (byte)(tmp >> 8 & 0xFF);

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });

        }

        public void SetNightSetpoint(int zone, int temp)
        {
            RvcMessage msg = new() { Dgn = 0x1FEF5 };
            msg.Data[0] = (byte)(1 + zone);
            msg.Data[1] = 0;
            var tmp = (ushort)((temp + 273) * 32);
            msg.Data[4] = (byte)(tmp & 0xFF);
            msg.Data[5] = (byte)(tmp >> 8 & 0xFF);

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void SetTime(DateTime dateTime)
        {
            RvcMessage msg = new();
            msg.Dgn = 0x1FFFF;
            msg.Priority = 6;
            msg.Data[0] = (byte)(dateTime.Year - 2000);
            msg.Data[1] = (byte)dateTime.Month;
            msg.Data[2] = (byte)dateTime.Day;
            msg.Data[3] = (byte)dateTime.DayOfWeek;
            msg.Data[4] = (byte)dateTime.Hour;
            msg.Data[5] = (byte)dateTime.Minute;
            msg.Data[6] = (byte)dateTime.Second;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void ClearErrors()
        {
            RvcMessage msg = new();
            msg.Dgn = (int)(0xEF00 + SaToRequest);
            msg.Priority = 6;
            msg.Data[0] = 0x81;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void SetSystemDuration(int hours)
        {
            if (hours < 1) hours = 1;
            if (hours > 100) hours = 100;

            RvcMessage msg = new();
            msg.Dgn = (int)(0xEF00 + SaToRequest);
            msg.Priority = 6;
            msg.Data[0] = 0xA7;
            msg.Data[1] = (byte)hours;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }


        public void SetEngineSetpoint(int deg)
        {
            if (deg < 0) deg = 1;
            if (deg > 80) deg = 80;

            RvcMessage msg = new();
            msg.Dgn = (int)(0xEF00 + SaToRequest);
            msg.Priority = 6;
            msg.Data[0] = 0xA7;
            msg.Data[3] = (byte)(deg + 40);

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }


        public void SetEngineDuration(int minutes)
        {
            if (minutes < 10) minutes = 10;
            if (minutes > 1450) minutes = 1450;

            RvcMessage msg = new();
            msg.Dgn = (int)(0xEF00 + SaToRequest);
            msg.Priority = 6;
            msg.Data[0] = 0xA7;
            msg.Data[4] = (byte)minutes;
            msg.Data[5] = (byte)(minutes >> 8);

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void SetPumpOverrideDuration(int minutes)
        {
            if (minutes < 2) minutes = 2;
            if (minutes > 60) minutes = 60;

            RvcMessage msg = new();
            msg.Dgn = (int)(0xEF00 + SaToRequest);
            msg.Priority = 6;
            msg.Data[0] = 0xA7;
            msg.Data[2] = (byte)minutes;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        // Кнопка ЭКО: проприетарный 0xA7, байт 6 биты 0-1 (00b - выкл, 01b - вкл), остальные байты FFh - не менять
        public void ToggleEco()
        {
            RvcMessage msg = new();
            msg.Dgn = (int)(0xEF00 + SaToRequest);
            msg.Priority = 6;
            msg.Data[0] = 0xA7;
            msg.Data[6] = (byte)(0xFC | (EcoMode ? 0 : 1));

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        // Ручной разбор воды: 0xA7, байт 6 биты 2-3. Биты 0-1 остаются 11b, чтобы не трогать ЭКО.
        public void ToggleManualWater()
        {
            RvcMessage msg = new();
            msg.Dgn = (int)(0xEF00 + SaToRequest);
            msg.Priority = 6;
            msg.Data[0] = 0xA7;
            msg.Data[6] = (byte)(0xF3 | ((ManualWater ? 0 : 1) << 2));

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }


        public void SetDayStart(int hours, int minutes)
        {
            if (minutes > 59) minutes = 59;
            if (hours > 23) minutes = 23;

            RvcMessage msg = new();
            msg.Dgn = 0x1FEF5;
            msg.Priority = 6;
            msg.Data[0] = 1;
            msg.Data[1] = 1;
            msg.Data[2] = (byte)hours;
            msg.Data[3] = (byte)minutes;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void SetNightStart(int hours, int minutes)
        {
            if (minutes > 59) minutes = 59;
            if (hours > 23) minutes = 23;

            RvcMessage msg = new();
            msg.Dgn = 0x1FEF5;
            msg.Priority = 6;
            msg.Data[0] = 1;
            msg.Data[1] = 0;
            msg.Data[2] = (byte)hours;
            msg.Data[3] = (byte)minutes;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void OverrideTempSensor(int zone, int temperature)
        {
            RvcMessage msg = new();
            msg.Dgn = 0x1FF9C;
            msg.Priority = 6;
            msg.Data[0] = (byte)(1 + zone);
            var tmp = (ushort)((temperature + 273) * 32);
            msg.Data[1] = (byte)tmp;
            msg.Data[2] = (byte)(tmp >> 8);

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        
        public void ClaimSourceAddress()
        {
            RvcMessage msg = new();
            msg.Dgn = ClaimDgn;
            msg.SourceAdress = SaToRequest;
            msg.Priority = 6;
            msg.Data[0] = 0;//No serial
            msg.Data[1] = 0;//No serial
            msg.Data[2] = 0;//No serial
            msg.Data[3] = 111; //Random manufacturers code
            msg.Data[4] = 0;
            msg.Data[5] = 0;
            msg.Data[6] = 0;
            msg.Data[7] = 0x80; //Dynamic address

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void RequestSourceAddress()
        {
            RvcMessage msg = new();
            msg.Dgn = 0xEA00 + SaToRequest;
            msg.SourceAdress = 254;
            msg.Priority = 6;
            msg.Data[0] = 0;
            msg.Data[1] = 238;
            msg.Data[2] = 0;

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        private bool garminStyleClaim = false;
        // Garmin sends ADDRESS_CLAIM as 0xEEFF (J1939 PDU1 with DA=global) instead of RV-C 0xEE00
        public bool GarminStyleClaim { get => garminStyleClaim; set => SetProperty(ref garminStyleClaim, value); }
        private int ClaimDgn => GarminStyleClaim ? 0xEEFF : 0xEE00;

        private string claimLog = "";
        public string ClaimLog { get => claimLog; private set => SetProperty(ref claimLog, value); }

        private List<int> occupiedAddresses = new() { 221, 222, 223 };

        public string OccupiedAddressesText
        {
            get => string.Join(", ", occupiedAddresses);
            set
            {
                var parsed = new List<int>();
                foreach (var token in value.Split(','))
                    if (int.TryParse(token.Trim(), out int sa) && sa >= 0 && sa <= 253)
                        parsed.Add(sa);
                occupiedAddresses = parsed;
                OnPropertyChanged();
            }
        }

        private void AddToClaimLog(string line)
        {
            ClaimLog += line + "\n";
        }

        private void RespondWithAddressClaim(int address)
        {
            RvcMessage claim = new();
            claim.Dgn = ClaimDgn;
            claim.SourceAdress = (byte)address;
            claim.Priority = 6;
            claim.Data[0] = 0xFF; claim.Data[1] = 0xFF;
            claim.Data[2] = 0x1F; claim.Data[3] = 0x50;
            claim.Data[4] = 0;    claim.Data[5] = 0; claim.Data[6] = 0;
            claim.Data[7] = 0x00; // Static (byte7=0), always beats HCU's dynamic (byte7=0x80)
            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = claim.ToCanMessage() });
            AddToClaimLog($"[{DateTime.Now:HH:mm:ss.fff}] → CLAIM {ClaimDgn:X4} SA={address} (simulator, static, wins)");
        }

        public void RequestPropPacket(byte packetCode)
        {
            RvcMessage msg = new();
            msg.Dgn = (int)(0xEF00 + SaToRequest);
            msg.Priority = 6;
            msg.Data[0] = 0xB0;
            msg.Data[1] = packetCode;
            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }

        public void RequestDgn()
        {
            RvcMessage msg = new();
            msg.Dgn = 0xEA00 + (GlobalDgnRequest ? 0xFF : SaToRequest);
            msg.Priority = 6;
            msg.Data[0] = (byte)(DgnToRequest&0xFF);
            msg.Data[1] = (byte)(DgnToRequest>>8 & 0xFF);
            msg.Data[2] = (byte)(DgnToRequest>>16 & 0xFF);
            msg.Data[3] = (InstanceToRequest);
            msg.Data[4] = (SubInstanceToRequest);

            NeedToTransmit?.Invoke(this, new NeedToTransmitEventArgs() { msgToTransmit = msg.ToCanMessage() });
        }


        void TimerCallback(object sender, EventArgs e)
        {
            if (Zones[zoneToOverride].BroadcastTemperature)
                OverrideTempSensor(zoneToOverride, Zones[zoneToOverride].RvcTemperature);
            zoneToOverride++;
            if (zoneToOverride > 4) zoneToOverride = 0;
        }




        private int tankTemperature;
        public int TankTemperature { set => SetProperty(ref tankTemperature, value); get => tankTemperature; }

        private int heatExchangerTemperature;
        public int HeatExchangerTemperature { set => SetProperty(ref heatExchangerTemperature, value); get => heatExchangerTemperature; }

        private int heaterTemperature;
        public int HeaterTemperature { set => SetProperty(ref heaterTemperature, value); get => heaterTemperature; }

        private int outsideTemperature;
        public int OutsideTemperature { set => SetProperty(ref outsideTemperature, value); get => outsideTemperature; }

        private int liquidLevel;
        public int LiquidLevel { set => SetProperty(ref liquidLevel, value); get => liquidLevel; }

        private pumpStatus_t heaterPumpStatus;
        public pumpStatus_t HeaterPumpStatus { set => SetProperty(ref heaterPumpStatus, value); get => heaterPumpStatus; }

        private pumpStatus_t waterPump1Status;
        public pumpStatus_t WaterPump1Status { set => SetProperty(ref waterPump1Status, value); get => waterPump1Status; }

        private pumpStatus_t waterPump2Status;
        public pumpStatus_t WaterPump2Status { set => SetProperty(ref waterPump2Status, value); get => waterPump2Status; }

        private BindingList<Trackable<pumpStatus_t>> auxPumpStatus = new();
        public BindingList<Trackable<pumpStatus_t>> AuxPumpStatus => auxPumpStatus;

        private bool heaterPumpOverride;
        public bool HeaterPumpOverride { set => SetProperty(ref heaterPumpOverride, value); get => heaterPumpOverride; }

        private bool pump1Override;
        public bool Pump1Override { set => SetProperty(ref pump1Override, value); get => pump1Override; }

        private bool pump2Override;
        public bool Pump2Override { set => SetProperty(ref pump2Override, value); get => pump2Override; }

        private bool heaterEnabled;
        public bool HeaterEnabled { set => SetProperty(ref heaterEnabled, value); get => heaterEnabled; }

        private bool elementEnabled;
        public bool ElementEnabled { set => SetProperty(ref elementEnabled, value); get => elementEnabled; }

        private bool ecoMode;
        public bool EcoMode { set => SetProperty(ref ecoMode, value); get => ecoMode; }

        private bool manualWater;
        public bool ManualWater { set => SetProperty(ref manualWater, value); get => manualWater; }

        private bool manualWaterAvailable;
        public bool ManualWaterAvailable { set => SetProperty(ref manualWaterAvailable, value); get => manualWaterAvailable; }

        private bool underfloorHeatingEnabled;
        public bool UnderfloorHeatingEnabled { set => SetProperty(ref underfloorHeatingEnabled, value); get => underfloorHeatingEnabled; }

        private bool enginePreheatEnabled;
        public bool EnginePreheatEnabled { set => SetProperty(ref enginePreheatEnabled, value); get => enginePreheatEnabled; }

        private bool domesticWater;
        public bool DomesticWater { set => SetProperty(ref domesticWater, value); get => domesticWater; }

        private BindingList<ZoneHandler> zones = new();
        public BindingList<ZoneHandler> Zones => zones;

        private ZoneHandler selectedZone = null;
        public ZoneHandler SelectedZone { set => SetProperty(ref selectedZone, value); get => selectedZone; }

        private int selectedZoneNumber;
        public int SelectedZoneNumber { set => SetProperty(ref selectedZoneNumber, value); get => selectedZoneNumber; }

        BindingList<Trackable<float>> auxTemp = new();
        public BindingList<Trackable<float>> AuxTemp => auxTemp;

        BindingList<Trackable<bool>> auxPumpOverride = new();
        public BindingList<Trackable<bool>> AuxPumpOverride => auxPumpOverride;

        BindingList<Trackable<int>> auxPumpEstimatedTime = new();
        public BindingList<Trackable<int>> AuxPumpEstimatedTime => auxPumpEstimatedTime;

        private int systemEstimatedTime;
        public int SystemEstimatedTime { set => SetProperty(ref systemEstimatedTime, value); get => systemEstimatedTime; }

        private int heaterPumpEstimatedTime;
        public int HeaterPumpEstimatedTime { set => SetProperty(ref heaterPumpEstimatedTime, value); get => heaterPumpEstimatedTime; }

        private int pump1EstimatedTime;
        public int Pump1EstimatedTime { set => SetProperty(ref pump1EstimatedTime, value); get => pump1EstimatedTime; }

        private int pump2EstimatedTime;
        public int Pump2EstimatedTime { set => SetProperty(ref pump2EstimatedTime, value); get => pump2EstimatedTime; }

        private int heaterTotalMinutes;
        public int HeaterTotalMinutes { set => SetProperty(ref heaterTotalMinutes, value); get => heaterTotalMinutes; }

        private int waterDuration;
        public int WaterDuration { set => SetProperty(ref waterDuration, value); get => waterDuration; }

        private int systemDuration;
        public int SystemDuration
        {
            get => systemDuration;
            set { if (SetProperty(ref systemDuration, value)) OnPropertyChanged(nameof(SystemDurationString)); }
        }

        private int enginePreheatSetpoint;
        public int EnginePreheatSetpoint { set => SetProperty(ref enginePreheatSetpoint, value); get => enginePreheatSetpoint; }

        private int enginePreheatDuration;
        public int EnginePreheatDuration
        {
            get => enginePreheatDuration;
            set { if (SetProperty(ref enginePreheatDuration, value)) OnPropertyChanged(nameof(EngineDurationString)); }
        }

        private static readonly TimeSpan FaultTimeout = TimeSpan.FromSeconds(3);
        private readonly Dictionary<byte, DateTime> faultLastSeen = new();

        public List<byte> ActiveFaultCodes => faultLastSeen
            .Where(kv => DateTime.Now - kv.Value < FaultTimeout)
            .Select(kv => kv.Key)
            .OrderBy(c => c)
            .ToList();

        public string FaultCodesString
        {
            get
            {
                var codes = ActiveFaultCodes;
                return codes.Count == 0
                    ? "No faults"
                    : string.Join(", ", codes.Select(c => $"{c}"));
            }
        }

        private byte saToRequest = 101;
        public byte SaToRequest { set => SetProperty(ref saToRequest, value); get => saToRequest; }

        private bool globalDgnRequest = false;
        public bool GlobalDgnRequest { set => SetProperty(ref globalDgnRequest, value); get => globalDgnRequest; }

        private int dgnToRequest = 0xFEEB;
        public int DgnToRequest { set => SetProperty(ref dgnToRequest, value); get => dgnToRequest; }

        private byte instanceToRequest = 1;
        public byte InstanceToRequest { set => SetProperty(ref instanceToRequest, value); get => instanceToRequest; }

        private byte subInstanceToRequest = 1;
        public byte SubInstanceToRequest { set => SetProperty(ref subInstanceToRequest, value); get => subInstanceToRequest; }

        private bool multipackInitiated = false;
        public bool MultipackInitiated { set => SetProperty(ref multipackInitiated, value); get => multipackInitiated; }

        private int multipackLength = 0;
        public int MultipackLength { set => SetProperty(ref multipackLength, value); get => multipackLength; }

        private int multipackPacketCount = 0;
        public int MultipackPacketCount { set => SetProperty(ref multipackPacketCount, value); get => multipackPacketCount; }

        private int multipackPacketDgn = 0;
        public int MultipackPacketDgn { set => SetProperty(ref multipackPacketDgn, value); get => multipackPacketDgn; }

        private string multipackString = "";
        public string MultipackString { set => SetProperty(ref multipackString, value); get => multipackString; }

        private byte[] multipackArray = new byte[1792];

        private bool[] packReceivedFlags = new bool[256];

        private bool multipackZeroBased = false;

        public string EngineDurationString
        {
            get
            {
                if (enginePreheatDuration <= 1440)
                    if (enginePreheatDuration % 60 == 0)
                        return $"{enginePreheatDuration / 60} H";
                    else
                        return $"{enginePreheatDuration / 60} H {enginePreheatDuration % 60} M";
                else return "Unlimited";
            }
        }

        private float underfloorCurrentTemp;
        public float UnderfloorCurrentTemp { set => SetProperty(ref underfloorCurrentTemp, value); get => underfloorCurrentTemp; }

        private int underfloorSetpoint;
        public int UnderfloorSetpoint { set => SetProperty(ref underfloorSetpoint, value); get => underfloorSetpoint; }

        private int underfloorHysteresis;
        public int UnderfloorHysteresis { set => SetProperty(ref underfloorHysteresis, value); get => underfloorHysteresis; }

        private bool underfloorPumpState;
        public bool UnderfloorPumpState { set => SetProperty(ref underfloorPumpState, value); get => underfloorPumpState; }

        private bool liquidLevelWarning;
        public bool LiquidLevelWarning { set => SetProperty(ref liquidLevelWarning, value); get => liquidLevelWarning; }

        private bool hotWaterPriority;
        public bool HotWaterPriority { set => SetProperty(ref hotWaterPriority, value); get => hotWaterPriority; }

        public string SystemDurationString
        {
            get
            {
                if (SystemDuration < 24)
                    return $"{systemDuration} H";
                else if (SystemDuration < 97)
                    if (SystemDuration % 24 == 0)
                        return $"{systemDuration / 24} D";
                    else
                        return $"{systemDuration / 24} D {systemDuration % 24} H";
                else return "Unlimited";
            }
        }

        private int pumpDuration;
        public int PumpDuration { set => SetProperty(ref pumpDuration, value); get => pumpDuration; }

        private int enginePreheatEstiamtedTime;
        public int EnginePreheatEstiamtedTime { set => SetProperty(ref enginePreheatEstiamtedTime, value); get => enginePreheatEstiamtedTime; }

        private int dayStartMinutes;
        public int DayStartMinutes
        {
            get => dayStartMinutes;
            set { if (SetProperty(ref dayStartMinutes, value)) OnPropertyChanged(nameof(DayStartString)); }
        }

        private int nightStartMinutes;
        public int NightStartMinutes
        {
            get => nightStartMinutes;
            set { if (SetProperty(ref nightStartMinutes, value)) OnPropertyChanged(nameof(NightStartString)); }
        }

        public string DayStartString
        {
            get
            {
                var ampm = "AM";
                if (DayStartMinutes >= 720)
                    ampm = "PM";

                if (App.Settings.UseImperial)
                    return $"{(DayStartMinutes / 60) % 12:D2}:{DayStartMinutes % 60:D2} {ampm}";

                else
                    return $"{DayStartMinutes / 60:D2}:{DayStartMinutes % 60:D2}";
            }
        }

        public string NightStartString
        {
            get
            {
                var ampm = "AM";
                if (DayStartMinutes >= 720)
                    ampm = "PM";

                if (App.Settings.UseImperial)
                    return $"{(NightStartMinutes / 60) % 12:D2}:{NightStartMinutes % 60:D2} {ampm}";

                else
                    return $"{NightStartMinutes / 60:D2}:{NightStartMinutes % 60:D2}";
            }
        }

        private byte[] heaterVersion;
        public byte[] HeaterVersion
        {
            get => heaterVersion;
            set { if (SetProperty(ref heaterVersion, value)) OnPropertyChanged(nameof(HeaterVersionString)); }
        }

        public string HeaterVersionString { get => $"{heaterVersion[0]:D03}.{heaterVersion[1]:D03}.{heaterVersion[2]:D03}.{heaterVersion[3]:D03}"; }

        private byte[] hcuVersion;
        public byte[] HcuVersion
        {
            get => hcuVersion;
            set { if (SetProperty(ref hcuVersion, value)) OnPropertyChanged(nameof(HcuVersionString)); }
        }

        public string HcuVersionString { get => $"{hcuVersion[0]:D03}.{hcuVersion[1]:D03}.{hcuVersion[2]:D03}.{hcuVersion[3]:D03}"; }

        private byte[] panelVersion;
        public byte[] PanelVersion
        {
            get => panelVersion;
            set { if (SetProperty(ref panelVersion, value)) OnPropertyChanged(nameof(PanelVersionString)); }
        }



        public string PanelVersionString { get => $"{panelVersion[0]:D03}.{panelVersion[1]:D03}.{panelVersion[2]:D03}.{panelVersion[3]:D03}"; }

        private int zoneToOverride = 0;

        heaterIcon heaterIconCode = 0;
        public heaterIcon HeaterIconCode { set => SetProperty(ref heaterIconCode, value); get => heaterIconCode; }

        private bool selected;
        public bool Selected { set => SetProperty(ref selected, value); get => selected; }

    }

}


