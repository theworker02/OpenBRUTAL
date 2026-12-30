//! OBQ1 compact snapshots, little endian with signed 1/1024 coordinates.
use crate::Result;
use std::collections::HashSet;
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Pose {
    pub id: i32,
    pub position: [f32; 3],
}
pub fn encode(tick: u64, poses: &[Pose]) -> Result<Vec<u8>> {
    if poses.len() > 74 {
        return Err("too many poses".into());
    }
    let mut data = b"OBQ1".to_vec();
    data.extend(tick.to_le_bytes());
    let mut ids = HashSet::new();
    for pose in poses {
        if !ids.insert(pose.id) {
            return Err("duplicate ID".into());
        }
        data.extend(pose.id.to_le_bytes());
        for x in pose.position {
            let scaled = x * 1024.;
            if !(-32768.0..=32767.0).contains(&scaled) {
                return Err("coordinate range".into());
            }
            data.extend((scaled.round_ties_even() as i16).to_le_bytes());
        }
    }
    Ok(data)
}
pub fn decode(data: &[u8]) -> Result<(u64, Vec<Pose>)> {
    if !(12..=752).contains(&data.len())
        || !(data.len() - 12).is_multiple_of(10)
        || !data.starts_with(b"OBQ1")
    {
        return Err("invalid packet".into());
    }
    let tick = u64::from_le_bytes(data[4..12].try_into().unwrap());
    let mut poses = Vec::new();
    let mut ids = HashSet::new();
    for record in data[12..].chunks_exact(10) {
        let id = i32::from_le_bytes(record[..4].try_into().unwrap());
        if !ids.insert(id) {
            return Err("duplicate ID".into());
        }
        let position =
            [4, 6, 8].map(|i| i16::from_le_bytes([record[i], record[i + 1]]) as f32 / 1024.);
        poses.push(Pose { id, position });
    }
    Ok((tick, poses))
}
#[test]
fn wire() {
    let bytes = include_bytes!("../tests/reference.obq");
    let a = Pose {
        id: -7,
        position: [-32., 32767. / 1024., 1.5],
    };
    let b = Pose {
        id: 101,
        position: [0.5 / 1024., 1.5 / 1024., -2.5 / 1024.],
    };
    let tick = 0xf123456789abcdef;
    assert_eq!(encode(tick, &[a, b]).unwrap(), bytes);
    let (t, poses) = decode(bytes).unwrap();
    assert_eq!(t, tick);
    assert_eq!(poses[1].position, [0., 2. / 1024., -2. / 1024.]);
    assert_eq!(encode(t, &poses).unwrap(), bytes);
    assert!(encode(t, &[a, a]).is_err());
    assert!(encode(
        t,
        &[Pose {
            id: 1,
            position: [32.; 3]
        }]
    )
    .is_err());
    assert!(decode(&bytes[..31]).is_err());
    let mut bad = *bytes;
    bad.copy_within(12..16, 22);
    assert!(decode(&bad).is_err());
}
