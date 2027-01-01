-- Stereo PCM16 impact mixer, 200 stereo frames per 120 Hz tick.
local Mix={}
Mix.__index=Mix
function Mix.new(ticks)
  assert(math.type(ticks)=="integer" and ticks>0 and ticks<=3600)
  return setmetatable({samples={},length=ticks*400,hits=0},Mix)
end
function Mix:hit(tick,id)
  assert(tick>=0 and tick*400<self.length and id>=0 and id<=2)
  self.hits=self.hits+1
  local period=80-id*16
  for k=0,math.min(4799,self.length//2-tick*200-1) do
    local idx=tick*400+k*2+1
    local triangle=4*math.abs(k%period-period//2)-period
    local sample=math.modf(triangle*(4800-k)/period)
    self.samples[idx]=(self.samples[idx] or 0)+sample*(3-id)
    self.samples[idx+1]=(self.samples[idx+1] or 0)+sample*(1+id)
  end
end
function Mix:wave()
  local bytes=self.length*2
  local header=string.pack("<c4I4c8I4I2I2I4I4I2I2c4I4","RIFF",bytes+36,"WAVEfmt ",16,
    1,2,24000,96000,4,16,"data",bytes)
  local chunks={header}
  for i=1,self.length do
    chunks[i+1]=string.pack("<i2",math.max(-32768,math.min(32767,self.samples[i] or 0)))
  end
  return table.concat(chunks)
end
return Mix
