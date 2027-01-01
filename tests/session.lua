local obr=require("openbrutal")
local function sample(name)
  local f=assert(io.open("samples/"..name..".obr","r"))
  local source=f:read("a"); f:close()
  return obr.session(source)
end
local steer=sample("steering")
for i=1,3 do assert(steer:step({1,0,0})==i*12) end
assert(steer:get("velocity",0)==36 and steer:step({0,0,1})==6)
for _=1,4 do assert(steer:step({0,0,1})==0) end
steer:reset()
assert(steer:step({0,0,0})==0)
local dock=sample("docking")
for _,x in ipairs({2,4,5,6,7,7.5,8,8}) do assert(dock:step({8})==x) end
local failed=obr.session("input ok; state x=[0]; x[0]+=1; assert(ok); return x[0];")
assert(failed:step({1})==1)
assert(not pcall(failed.step,failed,{0}))
assert(failed:step({1})==2)
assert(not pcall(obr.compile("for(i in range(0,10001)){} return 0;"),{}))
assert(obr.compile("let x=0; while(x<4){x+=1;} return x;")({})==4)
local init=obr.session("input n; state x=1/n; return x;")
assert(init:step({2})==0.5 and init:step({0})==0.5)
print("Session contracts passed")
