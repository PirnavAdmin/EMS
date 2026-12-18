

using System;

using System.Runtime.InteropServices;

namespace EMS.ActivityAgent

{

    public static class IdleTimeDetector

    {

        [StructLayout(LayoutKind.Sequential)]

        private struct LASTINPUTINFO

        {

            public uint cbSize;

            public uint dwTime;

        }

        [DllImport("user32.dll", SetLastError = true)]

        private static extern bool GetLastInputInfo(

            ref LASTINPUTINFO plii);

        public static int GetIdleSeconds()

        {

            var lastInputInfo = new LASTINPUTINFO

            {

                cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>()

            };

            bool success = GetLastInputInfo(ref lastInputInfo);

            if (!success)

            {

                throw new InvalidOperationException(

                    "Windows GetLastInputInfo failed.");

            }

            uint currentTick = unchecked((uint)Environment.TickCount);

            return SignalLogic.IdleSecondsFromTicks(currentTick, lastInputInfo.dwTime);

        }

    }

}

