// A decoded recording, one sample per millisecond, that is loud after the given near silence.
export function createFakeAudioBuffer(quietMilliseconds = 0) {
    const samples = new Float32Array(200).fill(0.5).fill(0.001, 0, quietMilliseconds);
    return { numberOfChannels: 2, sampleRate: 1000, getChannelData: () => samples };
}
