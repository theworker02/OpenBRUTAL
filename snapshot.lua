-- OBQ1 ticks use all 64 bits of a Lua integer, including its sign bit.
local M={}
local function quantize(x)
  local scaled=string.unpack("<f",string.pack("<f",x))*1024
  assert(scaled>=-32768 and scaled<=32767,"coordinate range")
  local lo=math.floor(scaled)
  if scaled-lo>0.5 or (scaled-lo==0.5 and lo%2~=0) then return lo+1 end
  return lo
end
function M.encode(tick,poses)
  assert(#poses<=74,"too many poses")
  local ids,out={},{string.pack("<c4i8","OBQ1",tick)}
  for _,p in ipairs(poses) do
    assert(not ids[p.id],"duplicate ID")
    ids[p.id]=true
    out[#out+1]=string.pack("<i4i2i2i2",p.id,quantize(p.x),quantize(p.y),quantize(p.z))
  end
  return table.concat(out)
end
function M.decode(data)
  assert(#data>=12 and #data<=752 and (#data-12)%10==0 and data:sub(1,4)=="OBQ1","invalid packet")
  local tick=string.unpack("<i8",data,5)
  local ids,poses={},{}
  for i=13,#data,10 do
    local id,x,y,z=string.unpack("<i4i2i2i2",data,i)
    assert(not ids[id],"duplicate ID")
    ids[id]=true
    poses[#poses+1]={id=id,x=x/1024,y=y/1024,z=z/1024}
  end
  return tick,poses
end
return M
