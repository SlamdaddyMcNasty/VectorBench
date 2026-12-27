#include <algorithm>
#include <cmath>
#include <complex>
#include <numbers>
#include <vector>

namespace {
constexpr int N=65536;
using Complex=std::complex<double>;
void fft(std::vector<Complex>& x) {
    for(int i=1,j=0;i<N;i++){
        int bit=N>>1;
        for(;j&bit;bit>>=1) j^=bit;
        j^=bit;
        if(i<j)std::swap(x[i],x[j]);
    }
    for(int len=2;len<=N;len*=2){
        auto step=std::polar(1.,-2*std::numbers::pi/len);
        for(int k=0;k<N;k+=len){
            Complex w=1;
            for(int j=0;j<len/2;j++){
                auto a=x[k+j],b=w*x[k+j+len/2];
                x[k+j]=a+b;
                x[k+j+len/2]=a-b;
                w*=step;
            }
        }
    }
    std::rotate(x.begin(),x.begin()+N/2,x.end());
}
}

// Whole periodic table. Integrate unwindowed power and display coherent-gain corrected Hann levels.
extern "C" __declspec(dllexport) int spectrum(const float* iq,float* db) noexcept {
    if(!iq||!db)return -1;
    try{
        std::vector<Complex> x(N);
        for(int i=0;i<N;i++)x[i]={iq[2*i],iq[2*i+1]};
        fft(x);
        double sum=0;
        for(auto v:x)sum+=std::norm(v);
        int low=0,high=N-1;
        double tail=0;
        while(low<N-1 && (tail+=std::norm(x[low]))<.005*sum)++low;
        tail=0;
        while(high>0 && (tail+=std::norm(x[high]))<.005*sum)--high;
        for(int i=0;i<N;i++){
            const double weight=(1-std::cos(2*std::numbers::pi*i/(N-1)))/(N-1);
            x[i]=Complex(iq[2*i],iq[2*i+1])*weight;
        }
        fft(x);
        for(int i=0;i<N;i++)db[i]=static_cast<float>(20*std::log10(std::max(1e-12,std::abs(x[i]))));
        return sum==0?0:high-low+1;
    }catch(...){return -1;}
}
