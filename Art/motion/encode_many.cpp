// Encode every line of a prompt file with one loaded LLM2Vec model: PROMPTS.txt -> 4096 floats a line.
#include "llm_text_encoder.hpp"
#include <chrono>
#include <fstream>
#include <iostream>
#include <string>
int main(int argc,char **argv) {
    auto encoder=kimodo::detail::llm_text_encoder::load(argv[1]);
    if (!encoder) { std::cerr<<encoder.error()<<"\n"; return 1; }
    std::ifstream in(argv[2]); std::ofstream out(argv[3],std::ios::binary|std::ios::trunc);
    std::string line; int n=0; auto start=std::chrono::steady_clock::now();
    while (std::getline(in,line)) {
        auto e=(*encoder)->encode(line);
        if (!e) { std::cerr<<e.error()<<"\n"; return 1; }
        out.write(reinterpret_cast<const char *>(e->data()),e->size()*sizeof(float)); out.flush(); n++;
        std::cerr<<n<<" "<<std::chrono::duration<double>(std::chrono::steady_clock::now()-start).count()<<"s "<<line<<"\n";
    }
}
