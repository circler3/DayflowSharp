using System;
using CommunityToolkit.Mvvm.Messaging;

namespace DayflowSharp.Services
{
    public class PlaybackMessage
    {
        public string? Path { get; }
        public PlaybackMessage(string? path) => Path = path;
    }

    public interface IPlaybackService
    {
        void Play(string? path);
        void Stop();
    }

    public class PlaybackService : IPlaybackService
    {
        private readonly IMessenger _messenger;

        public PlaybackService(IMessenger messenger)
        {
            _messenger = messenger;
        }

        public void Play(string? path)
        {
            _messenger.Send(new PlaybackMessage(path));
        }

        public void Stop()
        {
            _messenger.Send(new PlaybackMessage(null));
        }
    }
}
