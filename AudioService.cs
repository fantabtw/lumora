using System;
using NAudio.Wave;

namespace Glowbeat
{
    /// Listens to what the speakers play (WASAPI loopback — never the microphone) and derives level + beats.
    public class AudioService : IDisposable
    {
        WasapiLoopbackCapture _cap;
        double _lp, _avg = 0.001, _max = 0.01;
        volatile float _level, _pulse;
        DateTime _lastBeat = DateTime.MinValue;

        public float Level => _level;   // 0..1 smoothed loudness of the bass
        public float Pulse => _pulse;   // jumps to 1 on a beat, decays in Tick()

        public void Start()
        {
            try
            {
                _cap = new WasapiLoopbackCapture();
                _cap.DataAvailable += OnData;
                _cap.StartRecording();
            }
            catch { }
        }

        void OnData(object s, WaveInEventArgs e)
        {
            var fmt = _cap.WaveFormat;
            if (fmt.Encoding != WaveFormatEncoding.IeeeFloat || e.BytesRecorded == 0) return;
            int ch = fmt.Channels, frames = e.BytesRecorded / 4 / ch;
            double a = 1 - Math.Exp(-2 * Math.PI * 160 / fmt.SampleRate); // ~160 Hz low-pass = kick drum
            double sum = 0;
            for (int i = 0; i < frames; i++)
            {
                float x = 0;
                for (int c = 0; c < ch; c++) x += BitConverter.ToSingle(e.Buffer, (i * ch + c) * 4);
                x /= ch;
                _lp += a * (x - _lp);
                sum += _lp * _lp;
            }
            double rms = Math.Sqrt(sum / Math.Max(1, frames));
            _avg = _avg * 0.97 + rms * 0.03;
            _max = Math.Max(rms, _max * 0.9995);
            float lvl = (float)Math.Min(1, rms / Math.Max(_max, 0.002));
            _level = _level * 0.6f + lvl * 0.4f;
            if (rms > _avg * 1.35 && rms > 0.004 && (DateTime.Now - _lastBeat).TotalMilliseconds > 180)
            {
                _lastBeat = DateTime.Now;
                _pulse = 1f;
            }
        }

        public void Tick(double dt)
        {
            _pulse = (float)Math.Max(0, _pulse - dt * 3.2);
            if ((DateTime.Now - _lastBeat).TotalSeconds > 0.5) _level *= (float)Math.Pow(0.2, dt);
        }

        public void Dispose() { try { _cap?.StopRecording(); _cap?.Dispose(); } catch { } }
    }
}
