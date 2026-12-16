using System;
using System.Linq;
using System.Speech.Synthesis;

namespace AurasFaciles;

/// <summary>
/// Lee los avisos en voz alta con las voces de Windows (elige una voz en español si la hay).
/// Si la voz no está disponible (por ejemplo, en algunos entornos Wine/Mac), se desactiva sola.
/// </summary>
public sealed class Speech : IDisposable
{
    private SpeechSynthesizer? synth;
    private bool failed;

    public string? LastError { get; private set; }
    public string? VoiceName { get; private set; }

    public void Speak(string text, int rate, int volume)
    {
        if (failed || string.IsNullOrWhiteSpace(text)) return;

        try
        {
            if (synth == null)
            {
                synth = new SpeechSynthesizer();
                synth.SetOutputToDefaultAudioDevice();
                var spanish = synth.GetInstalledVoices()
                    .Where(v => v.Enabled)
                    .FirstOrDefault(v => v.VoiceInfo.Culture.TwoLetterISOLanguageName == "es");
                if (spanish != null) synth.SelectVoice(spanish.VoiceInfo.Name);
                VoiceName = synth.Voice.Name;
            }

            synth.Rate = Math.Clamp(rate, -10, 10);
            synth.Volume = Math.Clamp(volume, 0, 100);
            synth.SpeakAsync(text); // se encola si hay varios avisos seguidos
        }
        catch (Exception e)
        {
            failed = true;
            LastError = e.Message;
            Plugin.Log.Warning(e, "La voz no está disponible; se desactiva.");
        }
    }

    public void Dispose()
    {
        try
        {
            synth?.SpeakAsyncCancelAll();
            synth?.Dispose();
        }
        catch
        {
            // nada
        }
    }
}
