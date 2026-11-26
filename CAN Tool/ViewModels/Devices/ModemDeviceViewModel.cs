using System;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace OmniProtocol
{
    public partial class ModemDeviceViewModel : DeviceViewModel
    {
        public ModemDeviceViewModel(DeviceId id) : base(id)
        {
            ModemParams.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ModemViewModel.SerialReportSeq) && pullSerial)
                {
                    pullSerial = false;
                    SerialText = ModemParams.ReportedSerial;
                }
                if (e.PropertyName == nameof(ModemViewModel.PukReportSeq) && pullPuk)
                {
                    pullPuk = false;
                    PukText = ModemParams.ReportedPuk;
                }
            };
        }

        bool pullSerial;
        bool pullPuk;

        [ObservableProperty] private string serialText = "";
        [ObservableProperty] private string pukText = "";
        [ObservableProperty] private string ussdRequest = "";

        public void ToggleOnlySmsMode() => SendSettingFlag(0, !ModemParams.OnlySmsMode);
        public void ToggleFaultReport() => SendSettingFlag(2, !ModemParams.FaultReport);
        public void ToggleCmdAck()      => SendSettingFlag(4, !ModemParams.CmdAck);

        // PGN 60, sub-packet 1: 4 флага x 2 бита (00=off,01=on,11=без изменений).
        // Меняем только нужное поле, остальные оставляем "11" — те же поля, что и в статусе.
        private void SendSettingFlag(int bitShift, bool value)
        {
            byte d1 = 0b11111111;
            d1 &= (byte)~(0b11 << bitShift);
            d1 |= (byte)((value ? 1 : 0) << bitShift);

            var msg = new OmniMessage
            {
                Pgn = 60,
                ReceiverId = Id,
                Data = new byte[] { 1, d1, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF }
            };
            Transmit(msg.ToCanMessage());
        }

        // Force2gOnly (D[2]) / AllowRoaming (D[3]) - плоские байты вне 2-битной схемы D[1] (там
        // больше нет свободных пар бит) - см. ModemSettings::SendByteSetting в
        // C:\source\PU28-Timberline\User\Activity\ModemSettings.cpp. 0xFF = "без изменений".
        [RelayCommand]
        private void ToggleForce2gOnly() => SendByteSetting(2, !ModemParams.Force2gOnly);

        [RelayCommand]
        private void ToggleAllowRoaming() => SendByteSetting(3, !ModemParams.AllowRoaming);

        private void SendByteSetting(int byteIndex, bool value)
        {
            var data = new byte[] { 1, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF };
            data[byteIndex] = (byte)(value ? 1 : 0);

            var msg = new OmniMessage { Pgn = 60, ReceiverId = Id, Data = data };
            Transmit(msg.ToCanMessage());
        }

        // PGN1, (D[0]<<8)+D[1]==30 - см. ModemInternetInfo::SendAutoRegisterTrigger в
        // C:\source\PU28-Timberline\User\Activity\ModemInternetInfo.cpp и
        // Modem::startAutoRegister() на стороне модема.
        [RelayCommand]
        private void AutoRegister() => ExecuteCommand(30);

        // Пустые серийный номер и мастер-PIN. Серийник — PGN 60 пакет 6 (D[1..4]),
        // сборку не трогаем (D[5..6] = 0xFFFF). Мастер-PIN — PGN 1 команда 32, uint32 в D[2..5].
        [RelayCommand]
        private void GeneratePuk() => PukText = Random.Shared.Next(0, 100_000_000).ToString("D8");

        [RelayCommand]
        private void RequestSerial()
        {
            pullSerial = true;
            RequestIdentityPack(6);
        }

        [RelayCommand]
        private void RequestPuk()
        {
            pullPuk = true;
            RequestIdentityPack(8);
        }

        // PGN 6, запрошенный PGN 60, D[2] — номер подпакета. Ответ приходит тем же PGN 60.
        private void RequestIdentityPack(byte pack)
        {
            var msg = new OmniMessage
            {
                Pgn = 6,
                ReceiverId = Id,
                Data = new byte[] { 0, 60, pack, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF }
            };
            Transmit(msg.ToCanMessage());
        }

        [RelayCommand]
        private void ApplyIdentity()
        {
            if (uint.TryParse(SerialText, out uint serial) && serial != 0xFFFFFFFFu)
            {
                var msg = new OmniMessage
                {
                    Pgn = 60,
                    ReceiverId = Id,
                    Data = new byte[]
                    {
                        6,
                        (byte)(serial >> 24), (byte)(serial >> 16), (byte)(serial >> 8), (byte)serial,
                        0xFF, 0xFF, 0xFF
                    }
                };
                Transmit(msg.ToCanMessage());
            }

            if (PukText != null && PukText.Length == 8 && uint.TryParse(PukText, out uint puk))
                ExecuteCommand(32, (byte)(puk >> 24), (byte)(puk >> 16), (byte)(puk >> 8), (byte)puk);
        }

        // Строка 21: код USSD. Модем выполняет его и отвечает строкой 22.
        [RelayCommand]
        private void SendUssd()
        {
            var text = (UssdRequest ?? "").Trim();
            if (text.Length == 0) return;
            var bytes = Encoding.ASCII.GetBytes(text);
            if (bytes.Length > 31) return;

            const int id = 21;
            Transmit(new OmniMessage
            {
                Pgn = 61,
                ReceiverId = Id,
                Data = new byte[]
                {
                    1, 0xFF,
                    (byte)id, (byte)(id >> 8),
                    (byte)bytes.Length, (byte)(bytes.Length >> 8),
                    0, 0xFF
                }
            }.ToCanMessage());

            int packets = (bytes.Length + 4) / 5;
            for (int p = 0; p < packets; p++)
            {
                var data = new byte[] { (byte)id, (byte)(id >> 8), (byte)p, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF };
                for (int i = 0; i < 5 && p * 5 + i < bytes.Length; i++)
                    data[3 + i] = bytes[p * 5 + i];
                Transmit(new OmniMessage { Pgn = 62, ReceiverId = Id, Data = data }.ToCanMessage());
            }
        }
    }
}
