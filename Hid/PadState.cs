namespace DualSenseApp.Hid
{
    public enum SonyPadKind
    {
        DualSense,
        DualShock4,
        Generic
    }

    public sealed class PadState
    {
        public bool Valid;
        public SonyPadKind Kind;
        public bool Bluetooth;
        public int VendorId;
        public int ProductId;

        public int LX = 128, LY = 128, RX = 128, RY = 128;
        public int L2, R2;

        public bool Square, Cross, Circle, Triangle;
        public bool DpadUp, DpadRight, DpadDown, DpadLeft;
        public bool L1, R1, L2Click, R2Click, L3, R3;
        public bool Create, Options, Ps, Mute, TouchpadClick;

        public short GyroX, GyroY, GyroZ;
        public short AccelX, AccelY, AccelZ;

        public bool Touch1Active;
        public int Touch1X, Touch1Y;
        public bool Touch2Active;
        public int Touch2X, Touch2Y;

        public int BatteryPercent;
        public bool Charging;

        /// <summary>Battery data is known (generic pads and reduced reports have none).</summary>
        public bool HasBattery => Valid && Kind != SonyPadKind.Generic && BatteryPercent >= 0;

        /// <summary>Cheap fingerprint of everything the UI shows, to skip redundant repaints.</summary>
        public int VisualHash()
        {
            var h = new HashCode();
            h.Add(Valid); h.Add(Kind); h.Add(Bluetooth);
            h.Add(LX); h.Add(LY); h.Add(RX); h.Add(RY); h.Add(L2); h.Add(R2);
            int buttons =
                (Square ? 1 : 0) | (Cross ? 2 : 0) | (Circle ? 4 : 0) | (Triangle ? 8 : 0) |
                (DpadUp ? 16 : 0) | (DpadRight ? 32 : 0) | (DpadDown ? 64 : 0) | (DpadLeft ? 128 : 0) |
                (L1 ? 256 : 0) | (R1 ? 512 : 0) | (L3 ? 1024 : 0) | (R3 ? 2048 : 0) |
                (Create ? 4096 : 0) | (Options ? 8192 : 0) | (Ps ? 16384 : 0) | (Mute ? 32768 : 0) |
                (TouchpadClick ? 65536 : 0) | (Touch1Active ? 131072 : 0) | (Touch2Active ? 262144 : 0);
            h.Add(buttons);
            h.Add(Touch1X); h.Add(Touch1Y); h.Add(Touch2X); h.Add(Touch2Y);
            h.Add(BatteryPercent); h.Add(Charging);
            return h.ToHashCode();
        }

        public PadState Clone()
        {
            return (PadState)MemberwiseClone();
        }
    }
}
