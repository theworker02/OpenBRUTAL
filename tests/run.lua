local obr=require("openbrutal")
local count=0
for line in io.lines("tests/reference.txt") do
  local name,values,expected=line:match("^(%w+) (.-) = (.+)$")
  local f=assert(io.open("samples/"..name..".obr","r"))
  local evaluate=obr.compile(f:read("a")); f:close()
  local args={}
  for x in values:gmatch("%S+") do args[#args+1]=tonumber(x) end
  local actual=evaluate(args)
  assert(math.abs(actual-tonumber(expected))<1e-10,line.." got "..actual)
  count=count+1
end
assert(count==30)
assert(obr.compile("return 0 && (1/0) ? 2 : 4;")({})==4)
for _,code in ipairs({"return 1/0;", "let a=[2]; return a[1];","const x=1; x=2; return x;","repeat(10001){} return 1;","fn f()=f(); return f();"}) do
  assert(not pcall(obr.compile(code),{}),code)
end
print(count.." reference cases and guard checks passed")
