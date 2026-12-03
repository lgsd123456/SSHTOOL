using System;
using System.IO;
using System.Threading;

namespace KiroSSH.Services
{
    // Wraps a stream and throws OperationCanceledException on the next read/write after
    // cancellation, so a long upload/download stops in the middle of a file.
    public sealed class CancellableStream : Stream
    {
        private readonly Stream _inner;
        private readonly CancellationToken _token;

        public CancellableStream(Stream inner, CancellationToken token)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _token = token;
        }

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => _inner.CanSeek;
        public override bool CanWrite => _inner.CanWrite;
        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            _token.ThrowIfCancellationRequested();
            return _inner.Read(buffer, offset, count);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            _token.ThrowIfCancellationRequested();
            _inner.Write(buffer, offset, count);
        }

        public override void Flush() => _inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => _inner.SetLength(value);

        protected override void Dispose(bool disposing)
        {
            // The caller owns the inner stream.
            base.Dispose(disposing);
        }
    }
}
