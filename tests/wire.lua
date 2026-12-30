local wire=require("snapshot")
local file=assert(io.open("tests/reference.obq","rb"))
local bytes=file:read("a"); file:close()
local a={id=-7,x=-32,y=32767/1024,z=1.5}
local b={id=101,x=0.5/1024,y=1.5/1024,z=-2.5/1024}
assert(wire.encode(0xf123456789abcdef,{a,b})==bytes)
local tick,poses=wire.decode(bytes)
assert(tick==0xf123456789abcdef and poses[2].z==-2/1024)
assert(wire.encode(tick,poses)==bytes)
assert(not pcall(wire.encode,tick,{a,a}))
assert(not pcall(wire.encode,tick,{{id=2,x=32,y=0,z=0}}))
assert(not pcall(wire.decode,bytes:sub(1,31)))
assert(not pcall(wire.decode,bytes:sub(1,22)..bytes:sub(13,22)))
print("OBQ1 reference packet passed")
