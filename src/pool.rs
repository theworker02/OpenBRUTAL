//! Zero-based IDs. A free slot stores the next free index in its value.
use crate::Result;

pub struct IndexPool {
    slots: Vec<(i32, bool)>,
    head: Option<usize>,
    capacity: usize,
    grow: bool,
}
impl IndexPool {
    pub fn new(capacity: usize, grow: bool) -> Result<Self> {
        let mut pool = Self {
            grow,
            slots: vec![],
            head: None,
            capacity: 0,
        };
        pool.set_capacity(capacity)?;
        Ok(pool)
    }
    pub fn capacity(&self) -> usize {
        self.capacity
    }
    pub fn set_capacity(&mut self, capacity: usize) -> Result<()> {
        if capacity < self.slots.len() || capacity > i32::MAX as usize {
            return Err("invalid capacity".into());
        }
        self.capacity = capacity;
        Ok(())
    }
    pub fn try_add(&mut self) -> Option<usize> {
        if let Some(i) = self.head {
            self.head = usize::try_from(self.slots[i].0).ok();
            self.slots[i] = (-1, false);
            return Some(i);
        }
        let index = self.slots.len();
        if index == self.capacity {
            if !self.grow || index == i32::MAX as usize {
                return None;
            }
            self.capacity = (index * 2).clamp(4, i32::MAX as usize);
        }
        self.slots.push((-1, false));
        Some(index)
    }
    pub fn add(&mut self) -> Result<usize> {
        self.try_add().ok_or_else(|| "pool full".into())
    }
    pub fn get(&self, i: usize) -> Result<i32> {
        self.slots
            .get(i)
            .map(|s| s.0)
            .ok_or_else(|| "invalid index".into())
    }
    pub fn is_free(&self, i: usize) -> Result<bool> {
        self.slots
            .get(i)
            .map(|s| s.1)
            .ok_or_else(|| "invalid index".into())
    }
    pub fn set(&mut self, i: usize, value: i32) -> Result<()> {
        if self.is_free(i)? {
            return Err("protected link".into());
        }
        self.slots[i].0 = value;
        Ok(())
    }
    pub fn remove(&mut self, i: usize) -> Result<()> {
        if self.is_free(i)? {
            return Err("duplicate release".into());
        }
        self.slots[i] = (self.head.map_or(-1, |n| n as i32), true);
        self.head = Some(i);
        Ok(())
    }
    pub fn clear(&mut self) {
        self.slots.clear();
        self.head = None;
    }
}
#[test]
fn reuse() -> Result<()> {
    let mut p = IndexPool::new(0, false)?;
    assert!(p.try_add().is_none());
    p.set_capacity(2)?;
    assert_eq!((p.add()?, p.add()?), (0, 1));
    assert!(p.add().is_err());
    p.set(0, -1)?;
    assert!(!p.is_free(0)?);
    p.remove(0)?;
    p.remove(1)?;
    assert!(p.remove(1).is_err() && p.set(0, 9).is_err() && p.set_capacity(1).is_err());
    assert_eq!(p.get(1)?, 0);
    assert_eq!((p.add()?, p.add()?), (1, 0));
    p.clear();
    assert_eq!(p.add()?, 0);
    let mut growing = IndexPool::new(0, true)?;
    assert_eq!(growing.add()?, 0);
    assert!(growing.capacity() > 0);
    Ok(())
}
