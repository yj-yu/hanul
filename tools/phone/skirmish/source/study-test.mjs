// Plans are kept in the browser save. The simulation still decides which
// technologies are available and learns at most one each dawn.
import assert from 'node:assert/strict';
import {syllabus,remainingStudies,nextStudy} from '../dist/study.js';

const book=(id,cost,parents=[],opts={})=>({id,cost,parents,...opts});
const items=[book(0,50),book(1,10,[0]),book(2,20,[0]),
  book(3,25,[1,2]),book(4,70,[3]),book(5,10)];
const daily={learning:25,rate:10};
const before=structuredClone(items);
const course=syllabus(items,3,daily);
assert.deepEqual(course.ids,[0,1,2,3]);
assert.deepEqual(course.steps.map(d=>d.span),[3,1,2,2]);
assert.deepEqual(course.steps.map(d=>d.days),[3,4,6,8]);
assert.equal(course.total,105);
assert.equal(course.first,items[0]);
assert.equal(course.goal,items[3]);
assert.deepEqual(items,before);
assert.equal(syllabus(items,3,{learning:105,rate:0}).days,4);
assert.equal(syllabus(items,3,{learning:104,rate:0}).days,Infinity);
items[0].known=true;
items[2].current=true;
assert.deepEqual(syllabus(items,4,daily).ids,[2,1,3,4]);
assert.deepEqual(syllabus(items,1,daily).ids,[1]);
assert.equal(syllabus(items,0,daily),null);
assert.equal(syllabus(items,99,daily),null);
assert.equal(syllabus([book(1,20,[2])],1,daily),null);
assert.equal(syllabus([book(1,20,[2]),book(2,20,[1])],1,daily),null);

const m={knownStudies:[0],totalStudies:6,studyId:1,victor:-1};
assert.deepEqual(remainingStudies(course.ids,m),[1,2,3]);
assert.equal(nextStudy([1,2,3],m),-1);
assert.deepEqual(remainingStudies(course.ids,{...m,studyId:5}),[]);
const after={...m,knownStudies:[0,1],studyId:-1};
const queue=remainingStudies(course.ids,after);
assert.deepEqual(queue,[2,3]);
assert.equal(nextStudy(queue,after),2);
assert.equal(nextStudy(queue,{...after,encounter:{id:9}}),-1);
assert.equal(nextStudy(queue,{...after,victor:0}),-1);
assert.equal(nextStudy([],after),-1);
assert.deepEqual(remainingStudies(queue,{...after,victor:1}),[]);
for(const bad of [null,'2',[2,-1],[2,.1],[2,'3'],[2,3,2],[2,65536],[0,1,2,3,4,5,6]])
  assert.deepEqual(remainingStudies(bad,after),[]);
console.log('Study reservations, shared prerequisites, funding and stale saves OK');
