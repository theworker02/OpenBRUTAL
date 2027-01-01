//!HOOK MAIN
//!BIND HOOKED
//!DESC OpenBRUTAL Pulse - analytic spheres over a reflective stage

// Positions are decoded from the received OBQ1 packet in units of 1/1024.
const vec3 poses[] = vec3[](@HEIGHTS@);
vec3 altitude;
const vec3 lights = vec3(-0.47, 0.82, 0.32);

vec3 center(int i) {
    return vec3(float(i - 1) * 2.45, 0.88 + altitude[i], i == 1 ? -0.72 : 0.0);
}
vec3 paint(int i) {
    if (i == 0) return vec3(0.02, 0.91, 0.76);
    if (i == 1) return vec3(1.0, 0.23, 0.055);
    return vec3(0.43, 0.19, 1.0);
}
float hit(vec3 ro, vec3 rd, vec3 c) {
    vec3 v = ro - c;
    float b = dot(v, rd);
    float d = b*b - dot(v,v) + 0.7744;
    return d < 0.0 ? -1.0 : -b - sqrt(d);
}
vec3 tracePulse(vec3 ro, vec3 rd) {
    float nearest = 1000.0;
    int id = -1;
    for (int i=0; i<3; ++i) {
        float t = hit(ro,rd,center(i));
        if (t > 0.001 && t < nearest) { nearest = t; id = i; }
    }
    if (id < 0) return vec3(0.009,0.017,0.047) + vec3(0.035,0.056,0.10)*exp(-9.0*abs(rd.y+0.09));
    vec3 point = ro + rd*nearest;
    vec3 n = normalize(point-center(id));
    vec3 r = reflect(rd,n);
    float rim = pow(1.0-clamp(dot(n,-rd),0.0,1.0),3.0);
    float stripe = smoothstep(0.94,0.99,r.y + 0.27*r.x);
    float shine = pow(max(dot(r,normalize(lights)),0.0),54.0);
    vec3 base = paint(id)*(0.075+0.75*max(dot(n,lights),0.0)+0.3*rim);
    return base + 0.25*rim + 0.58*stripe + 1.5*shine;
}
vec4 hook() {
    altitude = poses[clamp(int(frame)-1,0,poses.length()-1)] / 1024.0;
    vec2 uv = HOOKED_pos*2.0-1.0;
    vec3 eye = vec3(0,3.55,10.7);
    vec3 ray = normalize(vec3(uv.x*1.77778,-uv.y-0.44,-3.0));
    vec3 col=tracePulse(eye,ray);
    if (ray.y < -0.0001) {
        float plane=-eye.y/ray.y;
        vec3 p=eye+plane*ray;
        bool floorVisible=true;
        float shade=1.0;
        for (int i=0; i<3; ++i) {
            vec3 c=center(i);
            float t=hit(eye,ray,c);
            if (t>0.0 && t<plane) floorVisible=false;
            vec3 delta=c-p;
            float gap=length(delta-normalize(lights)*max(0.0,dot(delta,normalize(lights))));
            shade*=0.38+0.62*smoothstep(0.5,1.1+0.22*c.y,gap);
            shade*=1.0-0.65*exp(-dot(delta,delta)*0.7);
        }
        if (floorVisible) {
            vec2 grid=abs(fract(p.xz*0.5+0.5)-0.5);
            float line=1.0-smoothstep(0.0,0.012,min(grid.x,grid.y));
            vec3 surface=vec3(0.023,0.045,0.083)*(1.0+0.34*line)*shade;
            vec3 reflection=tracePulse(p,reflect(ray,vec3(0,1,0)));
            col=mix(col,surface+reflection*0.26*shade,exp(-abs(p.z)*0.085));
        }
    }
    col*=1.0-0.22*dot(uv,uv);
    return vec4(pow(max(col,vec3(0.0)),vec3(0.454545)),1.0);
}
