-- OpenBRUTAL Script interpreter. No translation to Lua or host eval.
local M = {}
local function clamp(x,lo,hi) assert(lo<=hi,"inverted bounds"); return math.max(lo,math.min(hi,x)) end
local function blend(a,b,t) return a+(b-a)*t end
local function edge(a) return math.abs(a-math.floor(a+0.5)) end
local functions = {
  abs=math.abs, sin=math.sin, cos=math.cos, floor=math.floor, sqrt=math.sqrt,
  min=math.min, max=math.max, pow=function(a,b) return a^b end,
  clamp=clamp, lerp=blend,
  pingPong=function(x,n) assert(n>0); return n-math.abs(x%(2*n)-n) end,
  decay=function(a,b,t) assert(b>=0 and t>=0); return a*math.exp(-b*t) end,
  checker2=function(x,y) return (math.floor(x)+math.floor(y))%2 end,
  tileEdge=function(x,y) return math.min(edge(x),edge(y)) end,
  remapClamped=function(x,a,b,c,d) assert(b~=a); return blend(c,d,clamp((x-a)/(b-a),0,1)) end,
  smootherstep=function(a,b,x)
    assert(a<b); local t=clamp((x-a)/(b-a),0,1)
    return t*t*t*(t*(6*t-15)+10)
  end,
  hermite=function(a,b,m,n,t)
    local d=b-a
    return a+t*(m+t*(3*d-2*m-n+t*(m+n-2*d)))
  end,
  halton=function(i,b)
    assert(i>=0 and i%1==0 and b>=2 and b%1==0)
    local v,f=0,1
    while i>0 do f=f/b; v=v+f*(i%b); i=math.floor(i/b) end
    return v
  end
}
local precedence={["||"]=1,["&&"]=2,["=="]=3,["!="]=3,["<"]=4,[">"]=4,
  ["<="]=4,[">="]=4,["+"]=5,["-"]=5,["*"]=6,["/"]=6,["%"]=6}
local function apply(op,a,b)
  if op=="+" then return a+b elseif op=="-" then return a-b
  elseif op=="*" then return a*b elseif op=="/" then return a/b
  elseif op=="%" then return math.fmod(a,b) end
  local result=op=="==" and a==b or op=="!=" and a~=b or op=="<" and a<b
    or op==">" and a>b or op=="<=" and a<=b or op==">=" and a>=b
    or op=="&&" and (a~=0 and b~=0) or op=="||" and (a~=0 or b~=0)
  return result and 1 or 0
end
local function finite(x)
  assert(type(x)=="number" and math.abs(x)<math.huge,"expected finite number")
  return x+0.0
end
local function tokenize(source)
  local tokens,ends,stack={}, {}, {}
  for line in source:gmatch("[^\r\n]+") do
    local i=1
    while i<=#line do
      local w=line:match("^%s+",i)
      if w then i=i+#w
      elseif line:sub(i,i)=="#" then break
      else
        local token=line:match("^[_%a][_%w]*",i) or line:match("^%d+%.?%d*",i)
          or line:match("^[!<>=+*/%-]=",i) or line:match("^&&",i) or line:match("^||",i) or line:sub(i,i)
        tokens[#tokens+1]=token
        if token=="{" then stack[#stack+1]=#tokens
        elseif token=="}" then ends[assert(table.remove(stack),"unexpected }")]=#tokens end
        i=i+#token
      end
    end
  end
  assert(#stack==0,"unclosed block")
  return tokens,ends
end

function M.compile(source)
  local tokens,ends=tokenize(source)
  return function(inputs)
    local pos,steps,input,depth=1,0,0,0
    local scopes,fn={{}},{}
    local function take()
      steps=steps+1
      assert(steps<=100000,"instruction limit")
      pos=pos+1
      return assert(tokens[pos-1],"unexpected end")
    end
    local function eat(s) if tokens[pos]==s then take(); return true end end
    local function need(s) assert(eat(s),"expected "..s.." at token "..pos) end
    local function lookup(k)
      for i=#scopes,1,-1 do if scopes[i][k] then return scopes[i][k] end end
      error("unknown name "..k)
    end
    local expr,block
    local function invocation(name,args)
      if functions[name] then return functions[name](table.unpack(args)) end
      local f=assert(fn[name],"unknown function "..name)
      assert(#args==#f.names,"argument count")
      local saved,outer=pos,scopes
      scopes={outer[1],{}}
      for i,k in ipairs(f.names) do scopes[2][k]={value=args[i]} end
      pos=f.start+(f.simple and 0 or 1)
      local result
      if f.simple then result=expr(0,true); need(";") else result=block() end
      pos,scopes=saved,outer
      return assert(result,"missing return")
    end
    local function index(active)
      local n=expr(0,active); need("]")
      assert(n%1==0 and n>=0,"invalid array index")
      return n+1
    end
    expr=function(limit,active)
      depth=depth+1; assert(depth<=96,"expression depth")
      local k,x=take(),0
      if k=="-" then x=-expr(7,active)
      elseif k=="!" then x=expr(7,active)==0 and 1 or 0
      elseif k=="(" then x=expr(0,active); need(")")
      elseif tonumber(k) then x=tonumber(k)+0.0
      elseif eat("(") then
        if k=="len" then
          local id=take(); need(")")
          if active then x=#lookup(id).value end
        else
          local args={}
          if not eat(")") then
            repeat args[#args+1]=expr(0,active) until not eat(",")
            need(")")
          end
          if active then x=invocation(k,args) end
        end
      elseif eat("[") then
        local n=index(active)
        if active then x=assert(lookup(k).value[n],"array bounds") end
      elseif active then x=lookup(k).value end
      if active then x=finite(x) else x=0 end
      while (precedence[tokens[pos]] or 0)>limit do
        local op=take()
        local rhs=expr(precedence[op],active and not (op=="&&" and x==0 or op=="||" and x~=0))
        if active then x=finite(apply(op,x,rhs)) end
      end
      if limit==0 and eat("?") then
        local a=expr(0,active and x~=0); need(":")
        local b=expr(0,active and x==0)
        x=x~=0 and a or b
      end
      depth=depth-1
      return x
    end
    local function body(run)
      local stop=assert(ends[pos],"expected block")
      need("{")
      local answer
      if run then
        scopes[#scopes+1]={}
        answer=block()
        table.remove(scopes)
      end
      pos=stop+1
      return answer
    end
    block=function()
      while tokens[pos] and tokens[pos]~="}" do
        local k=take()
        if k=="return" then local v=expr(0,true); need(";"); return v
        elseif k=="if" or k=="repeat" then
          need("("); local n=expr(0,true); need(")")
          if k=="if" then
            local v=body(n~=0)
            if v then return v end
            if eat("else") then v=body(n==0); if v then return v end end
          else
            assert(n%1==0 and n>=0 and n<=10000,"repeat count")
            local start=pos
            if n==0 then body(false) end
            for _=1,n do pos=start; local v=body(true); if v then return v end end
          end
        elseif k=="fn" then
          local name,names=take(),{}; need("(")
          if not eat(")") then repeat names[#names+1]=take() until not eat(","); need(")") end
          local simple=eat("=")
          fn[name]={names=names,simple=simple,start=pos}
          if simple then while not eat(";") do take() end else body(false) end
        else
          if k=="let" or k=="const" or k=="input" then
            local name,v=take()
            assert(not scopes[#scopes][name],"duplicate name")
            if k=="input" then input=input+1; v=finite(inputs[input])
            else
              need("=")
              if eat("[") then
                v={}; repeat v[#v+1]=expr(0,true) until not eat(","); need("]")
              else v=expr(0,true) end
            end
            scopes[#scopes][name]={value=v,constant=k=="const"}
          else
            local slot=lookup(k); assert(not slot.constant,"constant")
            local obj,key=slot,"value"
            if eat("[") then obj,key=slot.value,index(true); assert(obj[key],"array bounds") end
            local op=take(); assert(op=="=" or op:match("^[+*/%-]=$"),"assignment")
            local v=expr(0,true)
            obj[key]=finite(op=="=" and v or apply(op:sub(1,1),obj[key],v))
          end
          need(";")
        end
      end
    end
    local value=assert(block(),"missing return")
    assert(input==#inputs,"unexpected inputs")
    return value
  end
end
return M
