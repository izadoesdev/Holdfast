"""Timber loads for the civilian art collection."""
from machines import SIDES
from mathutils import Vector


def log_stack(m, floor, front, rear, ties, colour):
    # District loads stay lashed in transit. Only the depot trucks use a moving Freight joint.
    radius=.26
    pitch=radius*3**.5
    for row,count in enumerate((4,3,2)):
        y=floor+radius+row*pitch
        for i in range(count):
            x=(2*i-count+1)*radius
            start=front+.057*((i+row)%4)
            end=rear-.081*((2*i+row)%5)
            m.pipe((x,y,start),(x,y,end),radius,"log" if (i+row)%3 else "wood",cap="plank",n=12)
            m.detail.pipe((x,y,end-.02),(x,y,end+.014),.173,"wood",cap="rope",n=12)
    # Follow the outside tangents of the stack around both shoulders.
    low=floor+radius
    top=low+2*pitch
    edge=[(4*radius,floor),(4*radius,low),(3*radius+pitch/2,low+radius/2),
          (radius+pitch/2,top+radius/2),(1.5*radius,top+pitch/2),(radius,top+radius)]
    for z in ties:
        m.block((0,top+radius,z),(2*radius,.047,.113),colour)
        for s in SIDES:
            for (x,y),(u,v) in zip(edge,edge[1:]):
                m.bar((s*x,y,z),(s*u,v,z),.047,.113,colour)
            m.block((s*4*radius,floor,z),(.115,.29,.15),"alloy")
