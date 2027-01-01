//! 24 kHz stereo PCM mixer for 120 Hz simulation events.
pub struct ImpactMix {
    samples: Vec<i32>,
    hits: usize,
}
impl ImpactMix {
    pub fn new(ticks: usize) -> Self {
        assert!((1..=3600).contains(&ticks));
        Self {
            samples: vec![0; ticks * 400],
            hits: 0,
        }
    }
    pub fn hits(&self) -> usize {
        self.hits
    }
    pub fn hit(&mut self, tick: usize, id: i32) {
        assert!((0..=2).contains(&id) && tick < self.samples.len() / 400);
        self.hits += 1;
        let period = 80 - 16 * id;
        for (k, frame) in self.samples[tick * 400..]
            .chunks_exact_mut(2)
            .take(4800)
            .enumerate()
        {
            let k = k as i32;
            let triangle = 4 * (k % period - period / 2).abs() - period;
            let sample = triangle * (4800 - k) / period;
            frame[0] = frame[0].saturating_add(sample * (3 - id));
            frame[1] = frame[1].saturating_add(sample * (1 + id));
        }
    }
    pub fn wave(&self) -> Vec<u8> {
        let size = (self.samples.len() * 2) as u32;
        let mut out = b"RIFF".to_vec();
        out.extend((36 + size).to_le_bytes());
        out.extend(b"WAVEfmt ");
        out.extend(16u32.to_le_bytes());
        out.extend(1u16.to_le_bytes());
        out.extend(2u16.to_le_bytes());
        out.extend(24000u32.to_le_bytes());
        out.extend(96000u32.to_le_bytes());
        out.extend(4u16.to_le_bytes());
        out.extend(16u16.to_le_bytes());
        out.extend(b"data");
        out.extend(size.to_le_bytes());
        for &sample in &self.samples {
            out.extend((sample.clamp(-32768, 32767) as i16).to_le_bytes());
        }
        out
    }
}
