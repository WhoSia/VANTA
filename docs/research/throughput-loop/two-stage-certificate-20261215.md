# Interval-certified queue ordering — 2026-12-15 KST

Research-only candidate 0011b9f. For the ideal two-stage two-inflight model of TwoStageOrder, makespan equals E_first + sum max(V_previous,E_next) + V_last. Given positive deterministic intervals for each stage cost, compare original and candidate orders. Pair terms by the common encoder cost E (or by the common verifier V). Same neighbor cancels exactly; otherwise lower-bound the old neighbor by its lower endpoint and upper-bound the new neighbor by its upper endpoint. The function max(t,x)-max(t,y) is monotone in t, so its minimum on the common variable interval occurs at an endpoint. Sum the term lower bounds and the unmatched final (or first) stage endpoint difference. Take the maximum of the two valid lower bounds. If strictly positive, the candidate beats baseline for every cost vector in the supplied box **under this model**. This is a conservative deterministic certificate, not a confidence interval. No real resource contention or latency-priority guarantee.

The implementation validates positive costs, permutation identities, 1–12 jobs and checked total upper cost. O(n) certificate once the two orders are known, separate from exponential exact nominal optimizer. C# integration adds 64 interval fixtures with exhaustive small integer cost grids and all six orders, independent recurrence and exact-cost controls; CI pending.

## Executed synthetic screening

JavaScript 32-bit LCG seed 20261215; advance state=(1664525*state+1013904223) mod 2^32, rand(n)=floor(state/2^32*n). For each d=0,2,5,10,20, generate 1000 new independent cohorts, six actual pairs each uniformly 1..50. Estimate each component as max(1,actual+rand(2d+1)-d), box [max(1,estimate-d),estimate+d]. This construction always contains the true component; not calibrated to media. Choose estimate-optimal order via all 720 permutations (first lexicographic on ties); evaluate true recurrence. Apply only if certificate >0; otherwise retain FIFO. Every bound <= true improvement; min slack 0 in each cohort. 5,000 cases, 3.6M nominal permutations. No true costs used to choose order.

| Absolute stage-cost error bound d | Accepted / 1000 | Nominal worse | Certified worse | Nominal mean reduction | Certificate-policy mean reduction |
|---|---:|---:|---:|---:|---:|
|0|985|0|0|15.6324%|15.6324%|
|2|928|3|0|15.6178%|15.3859%|
|5|527|7|0|15.1357%|9.9760%|
|10|14|41|0|13.0766%|0.2341%|
|20|0|128|0|9.2944%|0%|

Mean policy reduction includes abstentions as zero. Cohorts differ across d, not paired across noise levels. Proof is conditional on the ideal model and valid uncertainty box; no claims about real Windows performance. A wide box gives near-total abstention, a useful negative result. Next test local adjacent swaps that preserve more shared edges and tighter empirically justified intervals, with held-out real stage observations, mean/tail completion and contention. Keep production FIFO unchanged.
