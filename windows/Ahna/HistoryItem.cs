using System;

namespace Ahna;

/// Preview: 글자(클립보드) 전송이면 앞부분 한 줄 · Text: 그 글자 전체(지난 기록에서 다시 복사)
public sealed record HistoryItem(string Id, DateTimeOffset At, string Direction, string Name, long Bytes, string Device, string Status, string Session, string? Preview = null, string? Text = null);
