import Foundation

enum VoicePCM {
    // AVAudioRecorder may add padded metadata chunks. Optimise only complete
    // 16 kHz mono PCM16 captures; pass other formats through unchanged.
    private static func chunks(_ bytes: UnsafeRawBufferPointer) -> (Range<Int>, Range<Int>)? {
        func u16(_ offset: Int) -> Int {
            Int(UInt16(littleEndian: bytes.loadUnaligned(fromByteOffset: offset, as: UInt16.self)))
        }
        func u32(_ offset: Int) -> Int {
            Int(UInt32(littleEndian: bytes.loadUnaligned(fromByteOffset: offset, as: UInt32.self)))
        }
        guard bytes.count >= 44, bytes[0..<4].elementsEqual("RIFF".utf8),
              u32(4) == bytes.count - 8, bytes[8..<12].elementsEqual("WAVE".utf8) else { return nil }
        var next = 12
        var format: Range<Int>?, audio: Range<Int>?
        while next + 8 <= bytes.count {
            let tag = bytes[next..<(next + 4)], size = u32(next + 4), start = next + 8
            guard size <= bytes.count - start else { return nil }
            next = start + size + (size & 1)
            if tag.elementsEqual("fmt ".utf8) {
                guard format == nil, size >= 16, u16(start) == 1, u16(start + 2) == 1,
                      u32(start + 4) == 16_000, u32(start + 8) == 32_000,
                      u16(start + 12) == 2, u16(start + 14) == 16 else { return nil }
                format = start..<(start + 16)
            } else if tag.elementsEqual("data".utf8) {
                guard format != nil, audio == nil, size.isMultiple(of: 2) else { return nil }
                audio = start..<(start + size)
            }
        }
        guard next == bytes.count, let format = format, let audio = audio else { return nil }
        return (format, audio)
    }

    static func prepare(_ wav: Data) throws -> Data {
        try wav.withUnsafeBytes { (bytes: UnsafeRawBufferPointer) -> Data in
            guard let (format, audio) = chunks(bytes) else { return wav }
            func sample(_ index: Int) -> Int {
                Int(Int16(littleEndian: bytes.loadUnaligned(fromByteOffset: index, as: Int16.self)))
            }

            // Mirror VoiceRecorder.PrepareWave. The quiet edge threshold is
            // much lower than the activity threshold to protect soft speech.
            let frame = 640, padding = frame * 15
            var first = audio.upperBound, last = audio.lowerBound
            var peak = 0, quiet = 0, loud = 0, voiced = 0, softest = 32_768
            for start in stride(from: audio.lowerBound, to: audio.upperBound, by: frame) {
                let end = min(start + frame, audio.upperBound)
                var level = 0, previous = 0, crossings = 0
                for i in stride(from: start, to: end, by: 2) {
                    let value = sample(i)
                    if (previous ^ value) < 0 { crossings += 1 }
                    previous = value
                    level = max(level, abs(value))
                }
                peak = max(peak, level)
                if level <= 32 { quiet += 1; continue }
                first = min(first, start)
                last = end
                if level >= 512 {
                    loud += 1
                    if (2...80).contains(crossings) {
                        voiced += 1
                        softest = min(softest, level)
                    }
                }
            }
            guard peak > 0 else {
                throw MacError.message("没有收到有效录音，请检查麦克风后重试。",
                                       "No usable recording. Check your microphone and retry.")
            }
            guard voiced >= 6, voiced * 3 >= loud * 2 else { return wav }
            let from = first - audio.lowerBound >= padding + 10 * frame ? first - padding : audio.lowerBound
            let to = audio.upperBound - last >= padding + 10 * frame ? last + padding : audio.upperBound
            let gain = quiet >= 6 && peak >= softest * 2 && peak <= 6000 ? min(3, 12_000 / peak) : 1
            guard to - from < audio.count || gain > 1 else { return wav }

            // Rebuild the header so that metadata cannot retain stale offsets.
            var result = Data(capacity: 44 + to - from)
            func write(_ value: Int) {
                withUnsafeBytes(of: UInt32(value).littleEndian) { result.append(contentsOf: $0) }
            }
            result.append(contentsOf: "RIFF".utf8)
            write(36 + to - from)
            result.append(contentsOf: "WAVEfmt ".utf8)
            write(format.count)
            result.append(contentsOf: bytes[format])
            result.append(contentsOf: "data".utf8)
            write(to - from)
            result.append(contentsOf: bytes[from..<to])
            if gain > 1 {
                result.withUnsafeMutableBytes { (out: UnsafeMutableRawBufferPointer) in
                    for i in stride(from: from, to: to, by: 2) {
                        let value = sample(i) * gain
                        out[44 + i - from] = UInt8(truncatingIfNeeded: value)
                        out[45 + i - from] = UInt8(truncatingIfNeeded: value >> 8)
                    }
                }
            }
            return result
        }
    }
}
