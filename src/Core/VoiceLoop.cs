namespace Crawlspace2MP
{
    /// <summary>
    /// Keeps track of a sound clip that plays in a loop and is written while it plays: which block to fill next, and
    /// which blocks have been played and have to be wiped before the loop comes around to them again.
    /// </summary>
    internal sealed class VoiceLoop
    {
        private readonly int _length, _block, _lead;
        private readonly bool[] _written;
        private int _next = -1;

        public VoiceLoop(int length, int block, int lead)
        {
            _length = length;
            _block = block;
            _lead = lead;
            _written = new bool[length / block];
        }

        /// <summary>The start of the next block to write, or false when enough is written ahead of the play position.</summary>
        public bool NextToFill(int play, out int start)
        {
            int ahead = _next < 0 ? -1 : (_next - play + _length) % _length;
            // Too far ahead means that playback has overtaken it, after a long frame or while a scene loaded.
            if (ahead < 0 || ahead > _lead + _block * 4) _next = (play / _block + 3) % _written.Length * _block;
            else if (ahead >= _lead)
            {
                start = 0;
                return false;
            }
            start = _next;
            _written[start / _block] = true;
            _next = (_next + _block) % _length;
            return true;
        }

        /// <summary>The start of a block that has been played, or false when there is none left to wipe.</summary>
        public bool NextToWipe(int play, out int start)
        {
            // Leaves alone what is written ahead, the block that is playing, and the one before it.
            int first = play / _block - 1, last = _lead / _block + 6;
            for (int block = 0; block < _written.Length; block++)
            {
                if (!_written[block] || (block - first + _written.Length) % _written.Length <= last) continue;
                _written[block] = false;
                start = block * _block;
                return true;
            }
            start = 0;
            return false;
        }
    }
}
